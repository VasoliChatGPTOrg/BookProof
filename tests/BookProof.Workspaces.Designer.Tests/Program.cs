using Vipl.BookProof.Workspaces.TestFixtures;
using Xunit;

namespace Vipl.BookProof.Workspaces.Designer.Tests;

// #709 keeps View available alongside the Workspace page for custom layouts (#431).
public sealed class DesignerTests() : WorkspaceTests( new DesignerWorkspaceModule(),
    new( WorkspaceKind.Designer, WorkMode.Edit, StudioRibbonTab.Workspace, [ StudioRibbonTab.Home, StudioRibbonTab.Workspace, StudioRibbonTab.View ], [] ) )
{
    // #647. The saved module selection uses the stable ID even when the workspace label changes.
    [ Fact ]
    public void KeepsSelectionId() => AssertModuleId( "workspace.designer" );
}
