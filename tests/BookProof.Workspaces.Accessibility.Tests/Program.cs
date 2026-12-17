using Vipl.BookProof.Core;
using Vipl.BookProof.Workspaces.TestFixtures;
using Xunit;

namespace Vipl.BookProof.Workspaces.Accessibility.Tests;

// #647 and #470: keep fe54f9f4's exact layout, default, Compare fallback, Proofing restoration and disabled composition.
// The shared fixture now checks every saved tab, including those two.
public sealed class AccessibilityTests() : WorkspaceTests( new AccessibilityWorkspaceModule(),
    new( WorkspaceKind.Accessibility,
        WorkMode.Edit,
        StudioRibbonTab.Validation,
        [ StudioRibbonTab.Validation, StudioRibbonTab.Proofing, StudioRibbonTab.Epub, StudioRibbonTab.View ],
        [],
        EditingArrangement.Validation ) )
{
    // #647. The saved module selection uses the stable ID even when the workspace label changes.
    [ Fact ]
    public void KeepsSelectionId() => AssertModuleId( "workspace.accessibility" );
}
