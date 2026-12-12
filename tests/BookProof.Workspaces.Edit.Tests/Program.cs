using Vipl.BookProof.Core;
using Vipl.BookProof.Workspaces.Edit;
using Vipl.BookProof.Workspaces.TestFixtures;

// #647, #430 and #470 preserve the default editing ribbon and the legacy editing layout.
return WorkspaceChecks.Run( new EditWorkspaceModule(),
    new( WorkspaceKind.Edit,
        WorkMode.Edit,
        StudioRibbonTab.Home,
        [ StudioRibbonTab.Home, StudioRibbonTab.Styles, StudioRibbonTab.Design, StudioRibbonTab.Insert, StudioRibbonTab.References, StudioRibbonTab.Epub, StudioRibbonTab.Proofing, StudioRibbonTab.View ],
        [] ) );
