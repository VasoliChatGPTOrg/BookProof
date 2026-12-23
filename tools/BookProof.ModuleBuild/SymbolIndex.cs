using System.Security.Cryptography;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Vipl.BookProof.ModuleBuild;

internal sealed record SymbolFingerprint( string Id, string Accessibility, string Contract, string Implementation, string[] Dependencies );

internal sealed record SymbolIndex( string Context, SymbolFingerprint[] Symbols, string[] Fallback, string[] Identifiers )
{
    internal static string Hash( string value ) => Convert.ToHexStringLower( SHA256.HashData( Encoding.UTF8.GetBytes( value ) ) );

    internal static SymbolIndex Create( CSharpCompilation compilation, string context, IEnumerable<string> fallback )
    {
        var uncertain = new SortedSet<string>( fallback, StringComparer.Ordinal );
        var declarations = new Dictionary<string, Declaration>( StringComparer.Ordinal );
        foreach ( var tree in compilation.SyntaxTrees )
        {
            var model = compilation.GetSemanticModel( tree );
            var root = tree.GetRoot();
            if ( root.ContainsDirectives && root.DescendantTrivia().Any( trivia => trivia.IsKind( SyntaxKind.IfDirectiveTrivia ) ) )
            {
                uncertain.Add( "conditional compilation" );
            }
            Visit( root, model, null, declarations, uncertain );
        }
        return new SymbolIndex( context,
            [ .. declarations.OrderBy( pair => pair.Key, StringComparer.Ordinal )
            .Select( pair => pair.Value.Fingerprint( pair.Key ) ) ],
            [ .. uncertain ],
            [ .. compilation.SyntaxTrees
                .SelectMany( tree => tree.GetRoot().DescendantTokens() )
                .Where( token => token.IsKind( SyntaxKind.IdentifierToken ) )
                .Select( token => token.ValueText )
                .Distinct( StringComparer.Ordinal ).Order( StringComparer.Ordinal ) ] );
    }

    // A dependency belongs to the innermost declaration. Avoid attributing every method body to the containing type.
    private static void Visit( SyntaxNode node, SemanticModel model, Declaration? current,
        Dictionary<string, Declaration> declarations, SortedSet<string> uncertain )
    {
        if ( node is MemberDeclarationSyntax or VariableDeclaratorSyntax && model.GetDeclaredSymbol( node ) is { Kind: SymbolKind.NamedType or SymbolKind.Method or SymbolKind.Field or SymbolKind.Property or SymbolKind.Event } symbol )
        {
            if ( Identity( symbol ) is { } id )
            {
                if ( !declarations.TryGetValue( id, out current ) )
                {
                    current = new Declaration( symbol );
                    declarations.Add( id, current );
                }
                current.Add( node );
            }
            else
            {
                uncertain.Add( "unresolved declaration" );
            }
        }

        if ( current is not null && node is SimpleNameSyntax or BaseObjectCreationExpressionSyntax or AttributeSyntax or InvocationExpressionSyntax )
        {
            var info = model.GetSymbolInfo( node );
            current.Record( info.Symbol );
            foreach ( var candidate in info.CandidateSymbols )
            {
                current.Record( candidate );
            }
            switch ( node )
            {
                case InvocationExpressionSyntax invocation:
                    foreach ( var candidate in model.GetMemberGroup( invocation.Expression ) )
                    {
                        current.Record( candidate );
                    }
                    break;
                case SimpleNameSyntax name when model.GetTypeInfo( name ).Type?.TypeKind == TypeKind.Dynamic:
                    uncertain.Add( "dynamic binding" );
                    break;
            }
            if ( info.Symbol is IMethodSymbol method && ( method.ContainingType?.ToDisplayString() == "System.Type"
                || method.ContainingNamespace?.ToDisplayString() == "System.Reflection" ) )
            {
                uncertain.Add( "reflection" );
            }
        }
        foreach ( var child in node.ChildNodes() )
        {
            Visit( child, model, current, declarations, uncertain );
        }
    }

    private static string? Identity( ISymbol symbol )
    {
        var definition = ( ( symbol as IMethodSymbol )?.ReducedFrom ?? symbol ).OriginalDefinition;
        return definition.ContainingAssembly is { } assembly && definition.GetDocumentationCommentId() is { } id
            ? $"{assembly.Identity.Name}/{id}" : null;
    }

    private sealed class Declaration( ISymbol symbol )
    {
        private readonly StringBuilder _signatures = new();
        private readonly StringBuilder _bodies = new();
        private readonly SortedSet<string> _references = new( StringComparer.Ordinal );

        internal void Add( SyntaxNode declaration )
        {
            var header = declaration is VariableDeclaratorSyntax { Parent.Parent: BaseFieldDeclarationSyntax field } ? field : declaration;
            // Include attributes, default values, nullability, constants, constraints and accessor visibility.
            foreach ( var token in header.DescendantTokens( node => node == header
                || node is not ( MemberDeclarationSyntax or BlockSyntax or ArrowExpressionClauseSyntax ) ) )
            {
                if ( !token.IsKind( SyntaxKind.SemicolonToken ) )
                {
                    _signatures.Append( token.Text ).Append( '\0' );
                }
            }
            _bodies.Append( declaration.ToFullString() ).Append( '\0' );
            Record( symbol.ContainingType );
            if ( symbol is IMethodSymbol method )
            {
                Record( method.OverriddenMethod );
            }
        }

        internal void Record( ISymbol? reference )
        {
            if ( reference is { Kind: SymbolKind.Method or SymbolKind.NamedType or SymbolKind.Property or SymbolKind.Field or SymbolKind.Event } && Identity( reference ) is { } id )
            {
                _references.Add( id );
            }
        }

        internal SymbolFingerprint Fingerprint( string id ) => new( id, symbol.DeclaredAccessibility.ToString(),
            Hash( _signatures.ToString() ), Hash( _bodies.ToString() ), [ .. _references ] );
    }
}
