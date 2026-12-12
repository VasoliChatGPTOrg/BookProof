using Vipl.BookProof.Core;
using Vipl.BookProof.Workspaces.References;
using Vipl.BookProof.Workspaces.TestFixtures;

// #647, #430 and #470 preserve the references tools and optional Insert and Home tabs.
return WorkspaceChecks.Run( new ReferencesWorkspaceModule(),
    new( WorkspaceKind.References, WorkMode.Edit, StudioRibbonTab.References,
        [ StudioRibbonTab.References, StudioRibbonTab.View ],
        [ StudioRibbonTab.Home, StudioRibbonTab.Insert ] ) );
