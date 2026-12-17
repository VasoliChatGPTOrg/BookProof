using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace Vipl.BookProof.Build.Tests;

public sealed class DocumentOwnershipTests
{
    private const string SelectionOwner = "Studio/Documents/Selection/StudioWindow.ActiveDocument.cs";
    private const string RefreshOwner = "Studio/Documents/StudioWindow.Live.cs";

    // TD-83 (#636, 5f7a2a7d) and TD-86 (#639, 0e5a0c86). Check the original application scope once.
    [ Fact ]
    public void StudioCommandsUseTheDocumentOwners()
    {
        var app = Repository.Source( "App", "" );
        var writers = new HashSet<string>();
        var callers = new HashSet<string>();
        foreach ( var path in Directory.EnumerateFiles( app, "*.cs", SearchOption.AllDirectories ) )
        {
            var relative = Path.GetRelativePath( app, path ).Replace( '\\', '/' );
            if ( relative.Split( '/' ).Any( part => part is "obj" or "bin" ) )
                continue;

            foreach ( var node in Statements( Repository.Parse( "App", relative ) ) )
            {
                if ( node is AssignmentExpressionSyntax assignment && WritesSelection( assignment ) )
                {
                    writers.Add( relative );
                }
                if ( node is InvocationExpressionSyntax invocation && CallsRefresh( invocation ) )
                {
                    callers.Add( relative );
                }
            }
        }

        Assert.Equal( SelectionOwner, Assert.Single( writers ) );
        Assert.Equal( RefreshOwner, Assert.Single( callers ) );
    }

    // #636 and #639 also cover platform branches disabled in the current compilation.
    private static IEnumerable<SyntaxNode> Statements( CompilationUnitSyntax root ) =>
        root.DescendantNodes().Concat( root.DescendantTrivia()
            .Where( trivia => trivia.IsKind( SyntaxKind.DisabledTextTrivia ) )
            .SelectMany( trivia => SyntaxFactory.ParseCompilationUnit( trivia.ToFullString() ).DescendantNodes() ) );

    [ Fact ]
    public void DisabledCommandsCountButExamplesAndComparisonsDoNot()
    {
        var nodes = Statements( SyntaxFactory.ParseCompilationUnit( """
            // State.ActivePath = "example"; RefreshLiveAsync();
            if (State.ActiveSide == side) return;
            #if OTHER_HOST
            this.State.ActiveResources[side]
                = path;
            await this.RefreshLiveAsync();
            #endif
            """ ) ).ToArray();
        Assert.Single( nodes.OfType<AssignmentExpressionSyntax>(), WritesSelection );
        Assert.Single( nodes.OfType<InvocationExpressionSyntax>(), CallsRefresh );
    }

    private static bool WritesSelection( AssignmentExpressionSyntax assignment )
    {
        var indexed = assignment.Left as ElementAccessExpressionSyntax;
        if ( ( indexed?.Expression ?? assignment.Left ) is not MemberAccessExpressionSyntax member )
            return false;

        var state = member.Expression switch
        {
            IdentifierNameSyntax name => name.Identifier.ValueText,
            MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
            _ => null
        };
        return state == "State" && ( indexed is null
            ? member.Name.Identifier.ValueText is "ActiveSide" or "ActivePath"
            : member.Name.Identifier.ValueText == "ActiveResources" );
    }

    private static bool CallsRefresh( InvocationExpressionSyntax invocation ) => invocation.Expression switch
    {
        IdentifierNameSyntax name => name.Identifier.ValueText == "RefreshLiveAsync",
        MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText == "RefreshLiveAsync",
        MemberBindingExpressionSyntax binding => binding.Name.Identifier.ValueText == "RefreshLiveAsync",
        _ => false
    };

    // TD-86, #639. Structure changes capture every pane. Draft edits preserve the live editing position.
    [ Theory ]
    [ InlineData( "RefreshAfterStructureChangeAsync", true ) ]
    [ InlineData( "RefreshAfterDraftEditAsync", false ) ]
    public void RefreshIntentChoosesTheCapturePolicy( string name, bool capture )
    {
        var owner = Repository.Parse( "App", RefreshOwner );
        var method = Assert.Single( owner.DescendantNodes().OfType<MethodDeclarationSyntax>(), candidate => candidate.Identifier.ValueText == name );
        Assert.Empty( method.ParameterList.Parameters );
        var call = Assert.IsType<InvocationExpressionSyntax>( method.ExpressionBody?.Expression );
        Assert.True( CallsRefresh( call ) );
        var argument = Assert.Single( call.ArgumentList.Arguments );
        Assert.Equal( "captureLocations", argument.NameColon?.Name.Identifier.ValueText );
        Assert.Equal( capture ? SyntaxKind.TrueLiteralExpression : SyntaxKind.FalseLiteralExpression, argument.Expression.Kind() );
    }
}
