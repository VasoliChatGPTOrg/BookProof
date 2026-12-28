using Vipl.BookProof.Workspaces.TestFixtures;
using Xunit;

namespace Vipl.BookProof.Workspaces.Accessibility.Tests;

// #647 and #470: keep fe54f9f4's exact layout, default, Compare fallback, Proofing restoration and disabled composition.
// The shared fixture now checks every saved tab, including those two.
// #421 ("reading order, semantics, language, alt text, contrast, audit and exact navigation") opens it with the structure and the audit's rows.
public sealed class AccessibilityTests() : WorkspaceTests( new AccessibilityWorkspaceModule(),
    new( WorkspaceKind.Accessibility,
        WorkMode.Edit,
        StudioRibbonTab.Validation,
        [ StudioRibbonTab.Home, StudioRibbonTab.Validation, StudioRibbonTab.Structure, StudioRibbonTab.Proofing, StudioRibbonTab.Epub, StudioRibbonTab.View ],
        [],
        EditingArrangement.Validation )
    {
        Panes = [ "module-structure", "validation" ]
    } )
{
    // #647. The saved module selection uses the stable ID even when the workspace label changes.
    [ Fact ]
    public void KeepsSelectionId() => AssertModuleId( "workspace.accessibility" );
}
