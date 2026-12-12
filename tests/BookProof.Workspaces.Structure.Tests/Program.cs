using Vipl.BookProof.Core;
using Vipl.BookProof.Workspaces.BookStructure;
using Vipl.BookProof.Workspaces.TestFixtures;

// #647, #430 and #470 preserve the EPUB entry tab with shared validation and optional editing tools.
return WorkspaceChecks.Run( new StructureWorkspaceModule(),
    new( WorkspaceKind.Structure,
        WorkMode.Edit,
        StudioRibbonTab.Epub,
        [ StudioRibbonTab.Epub, StudioRibbonTab.Validation, StudioRibbonTab.View ],
        [ StudioRibbonTab.Home, StudioRibbonTab.Insert, StudioRibbonTab.References, StudioRibbonTab.Proofing ],
        EditingArrangement.Validation ) );
