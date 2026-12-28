using Vipl.BookProof.Workspaces.TestFixtures;

namespace Vipl.BookProof.Workspaces.Designer.Tests;

// #709 keeps View available alongside the Workspace page for custom layouts (#431).
public sealed class DesignerTests() : WorkspaceTests( new DesignerWorkspaceModule(),
    new( WorkspaceKind.Designer, WorkMode.Edit, StudioRibbonTab.Workspace, [ StudioRibbonTab.Home, StudioRibbonTab.Workspace, StudioRibbonTab.View ], [] ) )
{
}
