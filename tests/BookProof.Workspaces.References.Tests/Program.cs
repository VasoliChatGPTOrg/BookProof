using Vipl.BookProof.Core;
using Vipl.BookProof.Workspaces.References;
using Vipl.BookProof.Workspaces.TestFixtures;

namespace Vipl.BookProof.Workspaces.References.Tests;

// #647, #430 and #470 preserve the references tools and optional Insert and Home tabs.
public sealed class ReferencesTests() : WorkspaceTests( new ReferencesWorkspaceModule(),
    new( WorkspaceKind.References, WorkMode.Edit, StudioRibbonTab.References,
        [ StudioRibbonTab.References, StudioRibbonTab.View ],
        [ StudioRibbonTab.Home, StudioRibbonTab.Insert ] ) );
