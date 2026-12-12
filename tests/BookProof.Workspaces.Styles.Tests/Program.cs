using Vipl.BookProof.Core;
using Vipl.BookProof.Workspaces.Styles;
using Vipl.BookProof.Workspaces.TestFixtures;

// #647, #430 and #470 preserve the Styles entry tab and optional Home ribbon.
return WorkspaceChecks.Run( new StylesWorkspaceModule(),
    new( WorkspaceKind.Styles, WorkMode.Edit, StudioRibbonTab.Styles, [ StudioRibbonTab.Styles, StudioRibbonTab.Design, StudioRibbonTab.View ], [ StudioRibbonTab.Home ] ) );
