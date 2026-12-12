using Vipl.BookProof.Core;
using Vipl.BookProof.Workspaces.Review;
using Vipl.BookProof.Workspaces.TestFixtures;

// #647 and #470: Review starts on Proofing, exposes shared Validation and remembers the optional Home ribbon.
return WorkspaceChecks.Run( new ReviewWorkspaceModule(),
    new( WorkspaceKind.Review,
        WorkMode.Edit,
        StudioRibbonTab.Proofing,
        [ StudioRibbonTab.Proofing, StudioRibbonTab.Validation, StudioRibbonTab.View ],
        [ StudioRibbonTab.Home, StudioRibbonTab.Styles, StudioRibbonTab.References, StudioRibbonTab.Epub ],
        EditingArrangement.Proofreading ) );
