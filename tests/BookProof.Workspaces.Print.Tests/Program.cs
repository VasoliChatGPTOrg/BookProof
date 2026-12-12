using Vipl.BookProof.Core;
using Vipl.BookProof.Workspaces.Print;
using Vipl.BookProof.Workspaces.TestFixtures;

// #647, #430 and #470 preserve the V17 page, typesetting and output tabs plus optional Validation (#442).
return WorkspaceChecks.Run( new PrintWorkspaceModule(),
    new( WorkspaceKind.Print,
        WorkMode.Edit,
        StudioRibbonTab.PageLayout,
        [ StudioRibbonTab.PageLayout, StudioRibbonTab.Typesetting, StudioRibbonTab.Preparation, StudioRibbonTab.BookMatter, StudioRibbonTab.PrintOutput, StudioRibbonTab.View ],
        [ StudioRibbonTab.Validation ] ) );
