using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;
using static Vipl.BookProof.Build.Tests.Repository;

namespace Vipl.BookProof.Build.Tests;

public sealed partial class StudioPolicyTests
{
    // #659. Optional References owns native dialogs and the citation style picker.
    [ Fact ]
    public void ReferenceCommandsLeaveDialogsToTheModule()
    {
        var structure = Source( "App", "Studio/Structure" );
        var paths = Directory.EnumerateFiles( Source( "App", "Studio/References" ), "*.cs" )
            .Concat( Directory.EnumerateFiles( structure, "StudioWindow.Citation*.cs" ) )
            .Append( Path.Combine( structure, "StudioWindow.ReferenceImport.cs" ) )
            .Append( Path.Combine( structure, "StudioWindow.ZoteroConnection.cs" ) );
        Assert.All( paths,
            file =>
        {
            var unit = SyntaxFactory.ParseCompilationUnit( File.ReadAllText( file ) );
            Assert.DoesNotContain( unit.Usings, directive => directive.Name?.ToString() == "Vipl.BookProof.App.Dialogs.References" );
            Assert.DoesNotContain( unit.DescendantNodes().OfType<ObjectCreationExpressionSyntax>(),
                creation => creation.Type.GetLastToken().ValueText.EndsWith( "Dialog", StringComparison.Ordinal ) );
            Assert.DoesNotContain( unit.DescendantNodes().OfType<MemberAccessExpressionSyntax>(), member => member.Name.Identifier.ValueText == "ShowDialog" );
        } );
    }

    // TD-80, #654. Typing must not cancel source-changing commands.
    [ Fact ]
    public void CompletionHasADedicatedRequestSlot()
    {
        var studio = Source( "App", "Studio" );
        var files = Directory.EnumerateFiles( studio, "*.cs", SearchOption.AllDirectories );
        var owners = files.SelectMany( file => SyntaxFactory.ParseCompilationUnit( File.ReadAllText( file ) ).DescendantNodes()
            .OfType<FieldDeclarationSyntax>().Where( field => field.Declaration.Type.GetLastToken().ValueText == "SourceCommandWorkflows" )
            .SelectMany( field => field.Declaration.Variables.Select( variable => ( file, variable ) ) ) );
        var ( owner, declaration ) = Assert.Single( owners );
        Assert.Equal( Path.Combine( studio, "Editing", "StudioWindow.SourceEditing.cs" ).Replace( '\\', '/' ), owner.Replace( '\\', '/' ) );
        Assert.Equal( "_sourceEdits", declaration.Identifier.ValueText );
        Assert.NotNull( declaration.Initializer );
        var editor = File.ReadAllText( owner );
        Assert.DoesNotContain( File.ReadLines( owner ),
            line => line.Contains( "_sourceEdits", StringComparison.Ordinal )
            && ( line.Contains( "Completion", StringComparison.Ordinal ) || line.Contains( "CompleteSource", StringComparison.Ordinal ) ) );
        Assert.Contains( "SourceCompletionPresenter Completion => field ??= new( SourceHost, _sourceCompletion )", editor );
        Assert.Contains( "Completion.CompleteSourceAsync", editor );
        var presenter = File.ReadAllText( Source( "SourceEditing", "Completion/SourceCompletionPresenter.cs" ) );
        Assert.Contains( "LatestOperation requests", presenter );
        Assert.Contains( "CompleteSourceAsync() => requests.RunAsync(", presenter );
        Assert.Contains( "TypingCompletionTask = requests.RunAsync(", presenter );
        Assert.DoesNotContain( "SourceCommandWorkflows", presenter );
    }

    private static IEnumerable<string> Sources( string pattern ) =>
        Files( pattern ).Where( file => Path.GetRelativePath( Root, file ).Split( Path.DirectorySeparatorChar )[ 0 ] == "src" );

    // #667. The reviewed PNG reference sheet must never ship as an action icon.
    [ Fact ]
    public void ApplicationUsesNativeIconGeometry()
    {
        Assert.True( File.Exists( Source( "UI", "Assets/Icons/BookProof.Icons.axaml" ) ) );
        foreach ( var file in Sources( "*.axaml" ).Concat( Sources( "*.csproj" ) ).Concat( Sources( "*.cs" ) ) )
        {
            Assert.False( File.ReadAllText( file ).Contains( "icon-style-reference", StringComparison.Ordinal ), file );
        }
    }

    [ GeneratedRegex( @"\.([a-z][a-z0-9-]*)" ) ]
    private static partial Regex SelectorNames();

    // TD-30, #529 and #677. Require a selector for every styled class and a reader for every marker.
    [ Fact ]
    public void StyleNamesKeepTheirRoles()
    {
        var selectors = Sources( "*.axaml" )
            .SelectMany( file => XElement.Load( file ).DescendantsAndSelf().Attributes( "Selector" ) )
            .SelectMany( selector => SelectorNames().Matches( selector.Value ).Select( match => match.Groups[ 1 ].Value ) )
            .ToHashSet( StringComparer.Ordinal );
        var uses = new HashSet<string>( StringComparer.Ordinal );
        var readers = new HashSet<string>( StringComparer.Ordinal );
        foreach ( var file in Files( "*.cs" ) )
        {
            var parts = Path.GetRelativePath( Root, file ).Split( Path.DirectorySeparatorChar );
            if ( parts[ 0 ] == "tools" || parts[ ^ 1 ] == "StudioClasses.cs" )
                continue;
            var text = File.ReadAllText( file );
            if ( !text.Contains( "Classes", StringComparison.Ordinal ) && !text.Contains( "studio-", StringComparison.Ordinal )
                && !text.Contains( "Text(", StringComparison.Ordinal ) && !text.Contains( "Markers.", StringComparison.Ordinal ) )
                continue;
            var unit = SyntaxFactory.ParseCompilationUnit( text );
            var test = parts[ 0 ] == "tests";
            foreach ( var member in unit.DescendantNodes().OfType<MemberAccessExpressionSyntax>() )
            {
                if ( member.Expression is not ( IdentifierNameSyntax or MemberAccessExpressionSyntax ) )
                    continue;
                var path = member.ToString();
                if ( test )
                {
                    if ( path.Contains( "Markers.", StringComparison.Ordinal ) )
                    {
                        readers.Add( member.Name.Identifier.ValueText );
                    }
                }
                else if ( path.StartsWith( "StudioClasses.", StringComparison.Ordinal ) )
                {
                    uses.Add( path );
                    if ( member.Parent is ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax call }
                        && call.Expression.ToString().EndsWith( "Classes.Contains", StringComparison.Ordinal ) )
                    {
                        readers.Add( member.Name.Identifier.ValueText );
                    }
                }
            }
            foreach ( var literal in unit.DescendantNodes().OfType<LiteralExpressionSyntax>().Where( item => item.IsKind( SyntaxKind.StringLiteralExpression ) ) )
            {
                if ( test )
                {
                    readers.Add( literal.Token.ValueText );
                }
                else
                {
                    CheckLiteral( literal, parts[ 1 ], file );
                }
            }
        }
        var owner = Parse( "UI", "Themes/StudioClasses.cs" );
        foreach ( var type in owner.DescendantNodes().OfType<ClassDeclarationSyntax>() )
        {
            var group = type.Identifier.ValueText;
            foreach ( var field in type.Members.OfType<FieldDeclarationSyntax>() )
            {
                var variable = Assert.Single( field.Declaration.Variables );
                var name = variable.Identifier.ValueText;
                var value = variable.Initializer!.Value.GetFirstToken().ValueText;
                Assert.Contains( group == "StudioClasses" ? $"StudioClasses.{name}" : $"StudioClasses.{group}.{name}", uses );
                switch ( group )
                {
                    case "Markers":
                        Assert.DoesNotContain( value, selectors );
                        Assert.True( readers.Contains( name ) || readers.Contains( value ), name );
                        break;
                    case "Prefixes":
                        Assert.Contains( selectors, selector => selector.StartsWith( value, StringComparison.Ordinal ) );
                        break;
                    default:
                        Assert.Contains( value, selectors );
                        break;
                }
            }
        }
        Assert.Contains( "studio-file-error", selectors );
    }

    private static void CheckLiteral( LiteralExpressionSyntax literal, string project, string file )
    {
        var value = literal.Token.ValueText;
        Assert.False( value.StartsWith( "studio-", StringComparison.Ordinal ) && value.All( c => char.IsAsciiLetterOrDigit( c ) || c == '-' ), file );
        if ( literal.Parent is InitializerExpressionSyntax { Parent: AssignmentExpressionSyntax assignment } )
        {
            Assert.False( assignment.Left.ToString() == "Classes", file );
        }
        if ( literal.Parent is not ArgumentSyntax { Parent: ArgumentListSyntax { Parent: InvocationExpressionSyntax invocation } list } argument )
            return;
        if ( invocation.Expression is MemberAccessExpressionSyntax member && member.Expression.GetLastToken().ValueText == "Classes"
            && member.Name.Identifier.ValueText is "Add" or "Set" or "Remove" or "Contains" )
        {
            Assert.NotEqual( list.Arguments.First(), argument );
        }
        if ( project is "BookProof.App" or "BookProof.UI" && invocation.Expression is IdentifierNameSyntax { Identifier.ValueText: "Text" or "ChromeText" } )
        {
            Assert.False( list.Arguments.Count > 1 && list.Arguments.Last() == argument, file );
        }
    }
}
