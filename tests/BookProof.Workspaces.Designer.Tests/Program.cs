using Vipl.BookProof.Core;
using Vipl.BookProof.Workspaces.Designer;
using Vipl.BookProof.Workspaces.TestFixtures;

// #647, #430 and #470 preserve the View tab used to design custom layouts (#431).
return WorkspaceChecks.Run( new DesignerWorkspaceModule(),
    new( WorkspaceKind.Designer, WorkMode.Edit, StudioRibbonTab.View, [ StudioRibbonTab.View ], [] ) );
