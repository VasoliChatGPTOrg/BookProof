using Vipl.BookProof.Core;
using Vipl.BookProof.Workspaces.Styles;
using Vipl.BookProof.Workspaces.TestFixtures;

namespace Vipl.BookProof.Workspaces.Styles.Tests;

// #647, #430 and #470 preserve the Styles entry tab and optional Home ribbon.
public sealed class StylesTests() : WorkspaceTests( new StylesWorkspaceModule(),
    new( WorkspaceKind.Styles, WorkMode.Edit, StudioRibbonTab.Styles, [ StudioRibbonTab.Styles, StudioRibbonTab.Design, StudioRibbonTab.View ], [ StudioRibbonTab.Home ] ) );
