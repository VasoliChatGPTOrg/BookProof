using System.Reflection;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Formatting;
using Microsoft.CodeAnalysis.Host.Mef;
using Microsoft.CodeAnalysis.Text;

namespace Vipl.BookProof.CodeMetrics;

internal static class CodeStyle
{
    private const int MaximumFormattingPasses = 8;
    private const int MaximumInlineTokens = 40;
    private const int MinimumQueryStepsToWrap = 3;
    private const int MaximumInlineInitializerItems = 4;
    private const int MaximumInlineInitializerTokens = 16;
    private const int MaximumInlineInitializerWidth = 80;
    private const int IndentationSize = 4;

    internal static async Task<int> RunAsync( string[] args )
    {
        var root = Path.GetFullPath( args[ Array.IndexOf( args, "--root" ) + 1 ] );
        var write = args.Contains( "--write" );
        var filesIndex = Array.IndexOf( args, "--files-from" );
        var selected = filesIndex < 0 ? null : File.ReadAllLines( args[ filesIndex + 1 ] )
            .Select( path => Path.GetFullPath( Path.Combine( root, path ) ) ).ToHashSet();
        var assemblies = MefHostServices.DefaultAssemblies.Append( Assembly.Load( "Microsoft.CodeAnalysis.CSharp.Workspaces" ) ).Distinct();
        using var workspace = new AdhocWorkspace( MefHostServices.Create( assemblies ) );
        var project = workspace.AddProject( "Repository style", LanguageNames.CSharp )
            .WithParseOptions( new CSharpParseOptions( LanguageVersion.CSharp15 ) )
            .AddAnalyzerConfigDocument( ".editorconfig", SourceText.From( File.ReadAllText( Path.Combine( root, ".editorconfig" ) ) ), filePath: Path.Combine( root, ".editorconfig" ) ).Project;
        var changed = 0;
        string[] styledFolders = [ "src", "tests", "tools" ];
        foreach ( var directory in styledFolders.Select( folder => Path.Combine( root, folder ) ).Where( Directory.Exists ) )
        {
            foreach ( var path in Directory.GetFiles( directory, "*.cs", SearchOption.AllDirectories )
            .Where( path => ( selected is null || selected.Contains( path ) ) && !path.Split( Path.DirectorySeparatorChar ).Any( part => part is "bin" or "obj" or "Assets" ) ) )
            {
                var original = File.ReadAllText( path );
                var document = project.AddDocument( Path.GetFileName( path ), SourceText.From( original ), filePath: path );
                var syntax = await document.GetSyntaxRootAsync() ?? throw new InvalidDataException( path );
                var output = original;
                var stable = false;
                for ( var pass = 0; pass < MaximumFormattingPasses; pass ++ )
                {
                    var current = CSharpSyntaxTree.ParseText( output, new CSharpParseOptions( LanguageVersion.CSharp15 ) ).GetRoot();
                    var braced = new LayoutDelimiters().Visit( new RequiredBraces().Visit( current )! )!;
                    var formatted = await Formatter.FormatAsync( document.WithText( SourceText.From( braced.ToFullString() ) ) );
                    var formattedRoot = await formatted.GetSyntaxRootAsync() ?? throw new InvalidDataException( path );
                    var next = Spacing( formattedRoot ).TrimEnd() + "\n";
                    if ( next == output )
                    {
                        stable = true;
                        break;
                    }
                    output = next;
                }
                if ( !stable )
                {
                    throw new InvalidOperationException( "Formatting did not converge: " + path );
                }
                var final = CSharpSyntaxTree.ParseText( output, new CSharpParseOptions( LanguageVersion.CSharp15 ) ).GetRoot();
                if ( !WithoutBraces( syntax ).SequenceEqual( WithoutBraces( final ) ) )
                {
                    throw new InvalidOperationException( "Formatting changed a non-brace token: " + path );
                }

                if ( final.GetDiagnostics().Any( diagnostic => diagnostic.Severity == DiagnosticSeverity.Error ) )
                {
                    throw new InvalidOperationException( "Formatting produced invalid syntax: " + path );
                }

                if ( output == original )
                    continue;
                changed ++;
                Console.WriteLine( Path.GetRelativePath( root, path ) );
                if ( write )
                {
                    File.WriteAllText( path, output );
                }
            }
        }

        foreach ( var path in Directory.GetFiles( Path.Combine( root, "src" ), "*.axaml", SearchOption.AllDirectories ).Where( path => selected is null || selected.Contains( path ) ) )
        {
            var original = File.ReadAllText( path );
            var markup = XDocument.Parse( original );
            var output = markup.ToString() + "\n";
            if ( !XNode.DeepEquals( markup, XDocument.Parse( output ) ) )
            {
                throw new InvalidOperationException( "Markup formatting changed content: " + path );
            }

            if ( original == output )
                continue;
            changed ++;
            Console.WriteLine( Path.GetRelativePath( root, path ) );
            if ( write )
            {
                File.WriteAllText( path, output );
            }
        }
        Console.WriteLine( $"{changed} source files {( write ? "formatted" : "need formatting" )}." );
        return write || changed == 0 ? 0 : 1;
    }

    private static IEnumerable<( int Kind, string Text )> WithoutBraces( SyntaxNode root )
        => root.DescendantTokens().Where( token => !token.IsKind( SyntaxKind.OpenBraceToken ) && !token.IsKind( SyntaxKind.CloseBraceToken ) )
            .Select( token => ( token.RawKind, token.ValueText ) );

    private static string Spacing( SyntaxNode root )
    {
        var text = root.ToFullString();
        var source = SourceText.From( text );
        var queryGaps = LongQueryGaps( root, source );
        var edits = new List<( int Start, int Length, string Value )>();
        var tokens = root.DescendantTokens().Where( token => token.Span.Length > 0 ).ToArray();
        for ( var index = 0; index + 1 < tokens.Length; index ++ )
        {
            var left = tokens[ index ];
            var right = tokens[ index + 1 ];
            var start = left.Span.End;
            var length = right.SpanStart - start;
            var between = text.Substring( start, length );
            if ( between.Any( character => !char.IsWhiteSpace( character ) ) )
                continue;
            var gap = queryGaps.GetValueOrDefault( right.SpanStart ) ??
                ( EmptyPair( left, right ) ? "" : InlineGap( left, right, between ) ??
                    ContinuationGap( right, between, source ) ?? AccessorGap( left, right, source ) ??
                    MemberGap( left, right, source ) ?? BraceGap( left, right, source ) );
            if ( gap is null && !between.Contains( '\n' ) && !between.Contains( '\r' ) )
            {
                gap = Gap( left, right );
            }
            if ( gap is not null && gap != between )
            {
                edits.Add( ( start, length, gap ) );
            }
        }
        foreach ( var edit in edits.OrderByDescending( edit => edit.Start ) )
        {
            text = text.Remove( edit.Start, edit.Length ).Insert( edit.Start, edit.Value );
        }

        return text;
    }

    private static Dictionary<int, string> LongQueryGaps( SyntaxNode root, SourceText source )
    {
        var gaps = new Dictionary<int, string>();
        foreach ( var call in root.DescendantNodes().OfType<InvocationExpressionSyntax>() )
        {
            if ( !IsQueryStep( call.Expression ) ||
                 call.Parent is MemberAccessExpressionSyntax { Parent: InvocationExpressionSyntax } next && IsQueryStep( next ) )
                continue;

            var steps = new List<SyntaxToken>();
            ExpressionSyntax receiver = call;
            while ( receiver is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax member } && IsQueryStep( member ) )
            {
                steps.Add( member.OperatorToken );
                receiver = member.Expression;
            }
            if ( steps.Count < MinimumQueryStepsToWrap || call.DescendantTokens().Take( MaximumInlineTokens + 1 ).Count() <= MaximumInlineTokens )
                continue;
            var line = source.Lines.GetLineFromPosition( receiver.SpanStart );
            var indentation = line.ToString().TakeWhile( char.IsWhiteSpace ).Count() + IndentationSize;
            var gap = "\n" + new string( ' ', indentation );
            foreach ( var dot in steps )
            {
                gaps.Add( dot.SpanStart, gap );
            }
        }
        return gaps;
    }

    private static bool IsQueryStep( ExpressionSyntax expression ) => expression is MemberAccessExpressionSyntax member &&
        member.Name.Identifier.ValueText is nameof( Enumerable.Where ) or nameof( Enumerable.Select ) or nameof( Enumerable.SelectMany )
            or nameof( Enumerable.GroupBy ) or nameof( Enumerable.OrderBy ) or nameof( Enumerable.OrderByDescending )
            or nameof( Enumerable.ThenBy ) or nameof( Enumerable.ThenByDescending ) or nameof( Enumerable.Distinct )
            or nameof( Enumerable.DistinctBy ) or nameof( Enumerable.Skip ) or nameof( Enumerable.Take ) or nameof( Enumerable.Concat )
            or nameof( Enumerable.ToArray ) or nameof( Enumerable.ToList ) or nameof( Enumerable.ToDictionary )
            or nameof( Enumerable.ToLookup ) or nameof( Enumerable.ToHashSet );

    private static bool LayoutBrace( SyntaxToken token ) =>
        ( token.Kind() is SyntaxKind.OpenBraceToken or SyntaxKind.CloseBraceToken ) &&
        token.Parent is not ( InterpolationSyntax or PropertyPatternClauseSyntax ) &&
        ( token.Parent is not AccessorListSyntax list || !Automatic( list ) ) &&
        ( token.Parent is not InitializerExpressionSyntax initializer || !ShortInitializer( initializer ) );

    private static bool Automatic( AccessorListSyntax accessors ) => accessors.Parent is PropertyDeclarationSyntax &&
        accessors.Accessors.All( accessor => accessor.Body is null && accessor.ExpressionBody is null && accessor.AttributeLists.Count == 0 ) &&
        accessors.DescendantTrivia().All( trivia => trivia.IsKind( SyntaxKind.WhitespaceTrivia ) || trivia.IsKind( SyntaxKind.EndOfLineTrivia ) );

    private static bool ShortInitializer( InitializerExpressionSyntax initializer ) =>
        ( initializer.Kind() is SyntaxKind.ArrayInitializerExpression or SyntaxKind.CollectionInitializerExpression ) &&
        initializer.Expressions.Count <= MaximumInlineInitializerItems &&
        !initializer.DescendantNodes().Any( node => node is InitializerExpressionSyntax or AnonymousFunctionExpressionSyntax ) &&
        initializer.DescendantTrivia().All( trivia => trivia.IsKind( SyntaxKind.WhitespaceTrivia ) || trivia.IsKind( SyntaxKind.EndOfLineTrivia ) ) &&
        initializer.DescendantTokens().Count() <= MaximumInlineInitializerTokens &&
        initializer.DescendantTokens().Sum( token => token.Text.Length ) <= MaximumInlineInitializerWidth;

    private static string? InlineGap( SyntaxToken left, SyntaxToken right, string between )
    {
        var container = right.Parent?.AncestorsAndSelf().FirstOrDefault( node => node is AccessorListSyntax accessors && Automatic( accessors ) ||
            node is InitializerExpressionSyntax initializer && ShortInitializer( initializer ) );
        if ( container is null || !( container.Span.Contains( left.Span ) || right.IsKind( SyntaxKind.OpenBraceToken ) ) )
            return null;
        if ( container is AccessorListSyntax )
            return right.IsKind( SyntaxKind.SemicolonToken ) ? "" : " ";
        if ( left.IsKind( SyntaxKind.OpenBraceToken ) || right.IsKind( SyntaxKind.OpenBraceToken ) || right.IsKind( SyntaxKind.CloseBraceToken ) )
            return " ";
        return between.Contains( '\n' ) ? Gap( left, right ) ?? ( right.IsKind( SyntaxKind.CommaToken ) ? "" : " " ) : null;
    }

    private static bool EmptyPair( SyntaxToken left, SyntaxToken right ) =>
        left.IsKind( SyntaxKind.OpenParenToken ) && right.IsKind( SyntaxKind.CloseParenToken ) ||
        left.IsKind( SyntaxKind.OpenBracketToken ) && right.IsKind( SyntaxKind.CloseBracketToken );

    private static string? ContinuationGap( SyntaxToken right, string between, SourceText source )
    {
        if ( !between.Contains( '\n' ) )
            return null;
        var item = right.Parent?.AncestorsAndSelf().FirstOrDefault( node => node.GetFirstToken() == right &&
            node.Parent is ArgumentListSyntax or ParameterListSyntax or InitializerExpressionSyntax or CollectionExpressionSyntax );
        if ( item?.Parent is not { } parent )
            return null;
        var line = source.Lines.GetLineFromPosition( parent.SpanStart );
        var indentation = line.ToString().TakeWhile( char.IsWhiteSpace ).Count() + IndentationSize;
        return "\n" + new string( ' ', indentation );
    }

    private static string? MemberGap( SyntaxToken left, SyntaxToken right, SourceText source )
    {
        var previous = left.Parent?.AncestorsAndSelf().OfType<MemberDeclarationSyntax>().FirstOrDefault( member => member.GetLastToken() == left );
        var next = right.Parent?.AncestorsAndSelf().OfType<MemberDeclarationSyntax>().FirstOrDefault( member => member.GetFirstToken() == right );
        if ( previous is null || next is null || previous.Parent != next.Parent || previous is FieldDeclarationSyntax && next is FieldDeclarationSyntax )
            return null;
        if ( previous is PropertyDeclarationSyntax { AccessorList: { } before } && Automatic( before ) && next is PropertyDeclarationSyntax { AccessorList: { } after } && Automatic( after ) )
            return null;
        var indentation = source.Lines.GetLineFromPosition( right.SpanStart ).ToString().TakeWhile( char.IsWhiteSpace ).Count();
        return "\n\n" + new string( ' ', indentation );
    }

    private static string? AccessorGap( SyntaxToken left, SyntaxToken right, SourceText source )
    {
        var accessor = right.Parent?.AncestorsAndSelf().OfType<AccessorDeclarationSyntax>().FirstOrDefault( node => node.GetFirstToken() == right );
        if ( accessor?.Parent is not AccessorListSyntax list || Automatic( list ) )
            return null;
        var index = list.Accessors.IndexOf( accessor );
        if ( index == 0 || list.Accessors[ index - 1 ].GetLastToken() != left )
            return null;
        return "\n" + new string( ' ', BraceIndent( list.CloseBraceToken, source ) + IndentationSize );
    }

    private static int BraceIndent( SyntaxToken token, SourceText text )
    {
        static int Leading( SyntaxToken target, SourceText source )
        {
            var line = source.Lines.GetLineFromPosition( target.SpanStart );
            var prefix = source.ToString( Microsoft.CodeAnalysis.Text.TextSpan.FromBounds( line.Start, target.SpanStart ) );
            return prefix.All( char.IsWhiteSpace ) ? prefix.Length : - 1;
        }
        if ( token.Parent is InitializerExpressionSyntax { Parent: AssignmentExpressionSyntax assignment } )
        {
            return text.Lines.GetLineFromPosition( assignment.Left.SpanStart ).ToString().TakeWhile( char.IsWhiteSpace ).Count();
        }
        var own = Leading( token, text );
        if ( own >= 0 )
            return own;
        var closing = token.Parent!.ChildTokens().LastOrDefault( item => item.IsKind( SyntaxKind.CloseBraceToken ) );
        if ( closing.RawKind != 0 && Leading( closing, text ) is >= 0 and var closingIndent )
            return closingIndent;
        return text.Lines.GetLineFromPosition( token.Parent.SpanStart ).ToString().TakeWhile( char.IsWhiteSpace ).Count();
    }

    private static string? BraceGap( SyntaxToken left, SyntaxToken right, SourceText text )
    {
        if ( LayoutBrace( right ) )
            return "\n" + new string( ' ', BraceIndent( right, text ) );
        if ( left.IsKind( SyntaxKind.OpenBraceToken ) && LayoutBrace( left ) )
            return "\n" + new string( ' ', BraceIndent( left, text ) + IndentationSize );
        return null;
    }

    private static string? Gap( SyntaxToken left, SyntaxToken right )
    {
        if ( left.IsKind( SyntaxKind.ExclamationToken ) && left.Parent is PrefixUnaryExpressionSyntax ||
            right.IsKind( SyntaxKind.ExclamationToken ) && right.Parent is PostfixUnaryExpressionSyntax )
            return "";
        if ( Unspaced( left ) || Unspaced( right ) )
            return "";
        if ( left.IsKind( SyntaxKind.EqualsGreaterThanToken ) || right.IsKind( SyntaxKind.EqualsGreaterThanToken ) )
            return " ";
        if ( left.IsKind( SyntaxKind.OpenParenToken ) || right.IsKind( SyntaxKind.CloseParenToken ) ||
            left.IsKind( SyntaxKind.OpenBracketToken ) || right.IsKind( SyntaxKind.CloseBracketToken ) )
            return " ";
        if ( BinaryOperator( left ) || BinaryOperator( right ) )
            return " ";
        if ( left.Parent is PrefixUnaryExpressionSyntax prefix && prefix.OperatorToken == left )
            return " ";
        if ( right.Parent is PostfixUnaryExpressionSyntax postfix && postfix.OperatorToken == right )
            return " ";
        return null;
    }

    private static bool Unspaced( SyntaxToken token ) => token.Kind() is SyntaxKind.DotToken or
        SyntaxKind.ColonColonToken or SyntaxKind.MinusGreaterThanToken;

    private static bool BinaryOperator( SyntaxToken token ) => token.Parent switch
    {
        BinaryExpressionSyntax expression => expression.OperatorToken == token,
        AssignmentExpressionSyntax expression => expression.OperatorToken == token,
        EqualsValueClauseSyntax expression => expression.EqualsToken == token,
        ConditionalExpressionSyntax expression => expression.QuestionToken == token || expression.ColonToken == token,
        RangeExpressionSyntax expression => expression.OperatorToken == token,
        SpreadElementSyntax expression => expression.OperatorToken == token,
        OperatorDeclarationSyntax declaration => declaration.OperatorToken == token,
        _ => false
    };

    private sealed class LayoutDelimiters : CSharpSyntaxRewriter
    {
        private static SyntaxTriviaList NewLine( SyntaxTriviaList trivia )
            => trivia.Any( item => item.IsKind( SyntaxKind.EndOfLineTrivia ) ) ? trivia : trivia.Add( SyntaxFactory.ElasticLineFeed );

        private static SeparatedSyntaxList<T> Wrap<T>( SeparatedSyntaxList<T> items ) where T : SyntaxNode
        {
            if ( items.Sum( item => item.DescendantTokens().Count( token => token.Span.Length > 0 ) ) + items.SeparatorCount <= MaximumInlineTokens )
                return items;
            return SyntaxFactory.SeparatedList<T>( items.GetWithSeparators().Select( item => item.IsToken
                ? ( SyntaxNodeOrToken ) item.AsToken().WithTrailingTrivia( NewLine( item.AsToken().TrailingTrivia ) ) : item ) );
        }

        public override SyntaxNode? VisitArgumentList( ArgumentListSyntax node )
        {
            var visited = ( ArgumentListSyntax ) base.VisitArgumentList( node )!;
            return visited.WithArguments( Wrap( visited.Arguments ) );
        }

        public override SyntaxNode? VisitParameterList( ParameterListSyntax node )
        {
            var visited = ( ParameterListSyntax ) base.VisitParameterList( node )!;
            return visited.WithParameters( Wrap( visited.Parameters ) );
        }

        public override SyntaxNode? VisitInitializerExpression( InitializerExpressionSyntax node )
        {
            var visited = ( InitializerExpressionSyntax ) base.VisitInitializerExpression( node )!;
            return visited.WithExpressions( Wrap( visited.Expressions ) );
        }

        public override SyntaxNode? VisitCollectionExpression( CollectionExpressionSyntax node )
        {
            var visited = ( CollectionExpressionSyntax ) base.VisitCollectionExpression( node )!;
            return visited.WithElements( Wrap( visited.Elements ) );
        }
    }

    private sealed class RequiredBraces : CSharpSyntaxRewriter
    {
        private static StatementSyntax Body( StatementSyntax statement ) => statement is BlockSyntax or ReturnStatementSyntax or BreakStatementSyntax or ContinueStatementSyntax
            ? statement : SyntaxFactory.Block( statement.WithoutLeadingTrivia() ).WithLeadingTrivia( statement.GetLeadingTrivia() );

        public override SyntaxNode? VisitIfStatement( IfStatementSyntax node )
        {
            var visited = ( IfStatementSyntax ) base.VisitIfStatement( node )!;
            return visited.WithStatement( Body( visited.Statement ) );
        }

        public override SyntaxNode? VisitElseClause( ElseClauseSyntax node )
        {
            var visited = ( ElseClauseSyntax ) base.VisitElseClause( node )!;
            return visited.Statement is IfStatementSyntax ? visited : visited.WithStatement( Body( visited.Statement ) );
        }

        public override SyntaxNode? VisitForStatement( ForStatementSyntax node )
        {
            var visited = ( ForStatementSyntax ) base.VisitForStatement( node )!;
            return visited.WithStatement( Body( visited.Statement ) );
        }

        public override SyntaxNode? VisitForEachStatement( ForEachStatementSyntax node )
        {
            var visited = ( ForEachStatementSyntax ) base.VisitForEachStatement( node )!;
            return visited.WithStatement( Body( visited.Statement ) );
        }

        public override SyntaxNode? VisitForEachVariableStatement( ForEachVariableStatementSyntax node )
        {
            var visited = ( ForEachVariableStatementSyntax ) base.VisitForEachVariableStatement( node )!;
            return visited.WithStatement( Body( visited.Statement ) );
        }

        public override SyntaxNode? VisitWhileStatement( WhileStatementSyntax node )
        {
            var visited = ( WhileStatementSyntax ) base.VisitWhileStatement( node )!;
            return visited.WithStatement( Body( visited.Statement ) );
        }

        public override SyntaxNode? VisitDoStatement( DoStatementSyntax node )
        {
            var visited = ( DoStatementSyntax ) base.VisitDoStatement( node )!;
            return visited.WithStatement( Body( visited.Statement ) );
        }

        public override SyntaxNode? VisitUsingStatement( UsingStatementSyntax node )
        {
            var visited = ( UsingStatementSyntax ) base.VisitUsingStatement( node )!;
            return visited.WithStatement( Body( visited.Statement ) );
        }

        public override SyntaxNode? VisitLockStatement( LockStatementSyntax node )
        {
            var visited = ( LockStatementSyntax ) base.VisitLockStatement( node )!;
            return visited.WithStatement( Body( visited.Statement ) );
        }

        public override SyntaxNode? VisitFixedStatement( FixedStatementSyntax node )
        {
            var visited = ( FixedStatementSyntax ) base.VisitFixedStatement( node )!;
            return visited.WithStatement( Body( visited.Statement ) );
        }
    }
}
