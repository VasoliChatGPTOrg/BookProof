using Vipl.BookProof.Core;
using Vipl.BookProof.Workspaces.Reading;
using Vipl.BookProof.Workspaces.TestFixtures;

// #647, #430 and #470 preserve the Reading arrangement and annotation tools (#441).
return WorkspaceChecks.Run( new ReadingWorkspaceModule(),
    new( WorkspaceKind.Reading,
        WorkMode.Edit,
        StudioRibbonTab.Reading,
        [ StudioRibbonTab.Reading, StudioRibbonTab.Annotations, StudioRibbonTab.View ],
        [],
        EditingArrangement.Reading ) );
