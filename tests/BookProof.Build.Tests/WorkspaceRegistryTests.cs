using System.Text.Json;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace Vipl.BookProof.Build.Tests;

public sealed class WorkspaceRegistryTests
{
    // #647. The registry follows the persisted Core workspace identities in declaration order.
    [ Fact ]
    public void RegistryCoversEachWorkspaceInOrder()
    {
        var catalog = Repository.Parse( "Core", "Workspace/Surfaces/WorkspaceCatalog.cs" );
        var workspace = Assert.Single( catalog.DescendantNodes().OfType<EnumDeclarationSyntax>(),
            declaration => declaration.Identifier.ValueText == "WorkspaceKind" );
        using var registry = JsonDocument.Parse( File.ReadAllText( Path.Combine( Repository.Root, "build", "modules.json" ) ) );
        var entries = registry.RootElement.GetProperty( "workspaces" ).EnumerateObject().ToArray();
        Assert.Equal( workspace.Members.Select( member => member.Identifier.ValueText ), entries.Select( entry => entry.Name ) );
        Assert.All( entries, entry => Assert.False( string.IsNullOrWhiteSpace( entry.Value.GetString() ) ) );
    }
}
