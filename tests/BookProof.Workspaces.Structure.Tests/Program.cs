using Vipl.BookProof.Workspaces.TestFixtures;
using Xunit;

namespace Vipl.BookProof.Workspaces.BookStructure.Tests;

// #709 moves Structure ahead of EPUB with shared validation and optional editing tools. #421 and #463 open the workspace with the
// structure of the book, as the approved mock-up shows.
public sealed class StructureTests() : WorkspaceTests( new StructureWorkspaceModule(),
    new( WorkspaceKind.Structure,
        WorkMode.Edit,
        StudioRibbonTab.Structure,
        [ StudioRibbonTab.Home, StudioRibbonTab.Structure, StudioRibbonTab.Epub, StudioRibbonTab.Validation, StudioRibbonTab.View ],
        [ StudioRibbonTab.Insert, StudioRibbonTab.References, StudioRibbonTab.Proofing ],
        EditingArrangement.Validation )
    {
        Panes = [ "module-structure" ]
    } )
{
    // #647. The saved module selection uses the stable ID even when the workspace label changes.
    [ Fact ]
    public void KeepsSelectionId() => AssertModuleId( "workspace.structure" );
}
