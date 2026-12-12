using Vipl.BookProof.Core;
using Vipl.BookProof.Workspaces.Accessibility;
using Vipl.BookProof.Workspaces.TestFixtures;

// #647 and #470: keep fe54f9f4's exact layout, default, Compare fallback, Proofing restoration and disabled composition.
// The shared fixture now checks every saved tab, including those two.
return WorkspaceChecks.Run( new AccessibilityWorkspaceModule(),
    new( WorkspaceKind.Accessibility,
        WorkMode.Edit,
        StudioRibbonTab.Validation,
        [ StudioRibbonTab.Validation, StudioRibbonTab.Proofing, StudioRibbonTab.Epub, StudioRibbonTab.View ],
        [],
        EditingArrangement.Validation ) );
