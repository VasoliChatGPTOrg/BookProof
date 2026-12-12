using Vipl.BookProof.Core;
using Vipl.BookProof.Workspaces.Compare;
using Vipl.BookProof.Workspaces.TestFixtures;

// #647, #430 and #470 preserve the comparison layout and its optional validation and editing tabs.
return WorkspaceChecks.Run( new CompareWorkspaceModule(),
    new( WorkspaceKind.Compare,
        WorkMode.Compare,
        StudioRibbonTab.Compare,
        [ StudioRibbonTab.Home, StudioRibbonTab.Proofing, StudioRibbonTab.Compare, StudioRibbonTab.View ],
        [ StudioRibbonTab.Styles, StudioRibbonTab.Design, StudioRibbonTab.Insert, StudioRibbonTab.References, StudioRibbonTab.Epub, StudioRibbonTab.Validation ] ) );
