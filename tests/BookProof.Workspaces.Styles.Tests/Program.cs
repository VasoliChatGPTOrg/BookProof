using Vipl.BookProof.Workspaces.TestFixtures;
using Xunit;

namespace Vipl.BookProof.Workspaces.Styles.Tests;

// #647, #430 and #470 preserve the Styles entry tab and optional Home ribbon. #421 ("CSS hierarchy, computed/inherited properties,
// style usage/optimization") and the approved mock-up open it with the gallery, the classes and the Inspector.
public sealed class StylesTests() : WorkspaceTests( new StylesWorkspaceModule(),
    new( WorkspaceKind.Styles, WorkMode.Edit, StudioRibbonTab.Styles, [ StudioRibbonTab.Styles, StudioRibbonTab.Design, StudioRibbonTab.Format, StudioRibbonTab.View ], [ StudioRibbonTab.Home ] )
    {
        Panes = [ "styles", "module-style-inventory", "inspector" ]
    } )
{
    // #647. The saved module selection uses the stable ID even when the workspace label changes.
    [ Fact ]
    public void KeepsSelectionId() => AssertModuleId( "workspace.styles" );
}
