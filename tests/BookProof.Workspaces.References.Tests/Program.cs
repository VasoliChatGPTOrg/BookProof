using Vipl.BookProof.Core;
using Vipl.BookProof.Workspaces.TestFixtures;
using Xunit;

namespace Vipl.BookProof.Workspaces.References.Tests;

// #647, #430 and #470 preserve the references tools and optional Insert and Home tabs.
public sealed class ReferencesTests() : WorkspaceTests( new ReferencesWorkspaceModule(),
    new( WorkspaceKind.References, WorkMode.Edit, StudioRibbonTab.References,
        [ StudioRibbonTab.References, StudioRibbonTab.View ],
        [ StudioRibbonTab.Home, StudioRibbonTab.Insert ] ) )
{
    // #647. The saved module selection uses the stable ID even when the workspace label changes.
    [ Fact ]
    public void KeepsSelectionId() => AssertModuleId( "workspace.references" );
}
