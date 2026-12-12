using Vipl.BookProof.Core;
using Vipl.BookProof.Workspaces.Automation;
using Vipl.BookProof.Workspaces.TestFixtures;

// #647, #430 and #470 preserve the automation entry tab, shared validation and optional EPUB tools (#598).
return WorkspaceChecks.Run( new AutomationWorkspaceModule(),
    new( WorkspaceKind.Automation,
        WorkMode.Edit,
        StudioRibbonTab.Automation,
        [ StudioRibbonTab.Automation, StudioRibbonTab.Validation, StudioRibbonTab.View ],
        [ StudioRibbonTab.Epub ] ) );
