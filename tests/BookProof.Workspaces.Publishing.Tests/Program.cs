using Vipl.BookProof.Core;
using Vipl.BookProof.Workspaces.Publishing;
using Vipl.BookProof.Workspaces.TestFixtures;

// #647, #430 and #470 preserve the publishing entry tab and shared validation (#600).
return WorkspaceChecks.Run( new PublishingWorkspaceModule(),
    new( WorkspaceKind.Publishing,
        WorkMode.Edit,
        StudioRibbonTab.Publishing,
        [ StudioRibbonTab.Publishing, StudioRibbonTab.Epub, StudioRibbonTab.Validation, StudioRibbonTab.View ],
        [ StudioRibbonTab.Proofing ] ) );
