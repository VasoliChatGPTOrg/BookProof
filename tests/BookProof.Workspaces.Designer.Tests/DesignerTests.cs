using Vipl.BookProof.Core;
using Vipl.BookProof.Workspaces.Designer;
using Vipl.BookProof.Workspaces.TestFixtures;

namespace Vipl.BookProof.Workspaces.Designer.Tests;

// #647, #430 and #470 preserve the View tab used to design custom layouts (#431).
public sealed class DesignerTests() : WorkspaceTests( new DesignerWorkspaceModule(),
    new( WorkspaceKind.Designer, WorkMode.Edit, StudioRibbonTab.View, [ StudioRibbonTab.View ], [] ) );
