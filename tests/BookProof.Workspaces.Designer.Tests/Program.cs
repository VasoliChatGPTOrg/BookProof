using Vipl.BookProof.Core;
using Vipl.BookProof.Workspaces.TestFixtures;
using Xunit;

namespace Vipl.BookProof.Workspaces.Designer.Tests;

// #647, #430 and #470 preserve the View tab used to design custom layouts (#431).
public sealed class DesignerTests() : WorkspaceTests( new DesignerWorkspaceModule(),
    new( WorkspaceKind.Designer, WorkMode.Edit, StudioRibbonTab.View, [ StudioRibbonTab.View ], [] ) )
{
    // #647. The saved module selection uses the stable ID even when the workspace label changes.
    [ Fact ]
    public void KeepsSelectionId() => AssertModuleId( "workspace.designer" );
}
