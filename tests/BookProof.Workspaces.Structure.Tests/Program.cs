using Vipl.BookProof.Core;
using Vipl.BookProof.Workspaces.TestFixtures;
using Xunit;

namespace Vipl.BookProof.Workspaces.BookStructure.Tests;

// #647, #430 and #470 preserve the EPUB entry tab with shared validation and optional editing tools.
public sealed class StructureTests() : WorkspaceTests( new StructureWorkspaceModule(),
    new( WorkspaceKind.Structure,
        WorkMode.Edit,
        StudioRibbonTab.Epub,
        [ StudioRibbonTab.Epub, StudioRibbonTab.Validation, StudioRibbonTab.View ],
        [ StudioRibbonTab.Home, StudioRibbonTab.Insert, StudioRibbonTab.References, StudioRibbonTab.Proofing ],
        EditingArrangement.Validation ) )
{
    // #647. The saved module selection uses the stable ID even when the workspace label changes.
    [ Fact ]
    public void KeepsSelectionId() => AssertModuleId( "workspace.structure" );
}
