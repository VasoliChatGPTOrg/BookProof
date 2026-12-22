using Vipl.BookProof.Workspaces.TestFixtures;
using Xunit;

namespace Vipl.BookProof.Workspaces.References.Tests;

// #647, #430 and #470 preserve the references tools and optional Insert and Home tabs. #421 and #467 open the workspace with the notes, the
// index and the sources of the book, as the approved mock-up shows.
public sealed class ReferencesTests() : WorkspaceTests( new ReferencesWorkspaceModule(),
    new( WorkspaceKind.References, WorkMode.Edit, StudioRibbonTab.References,
        [ StudioRibbonTab.References, StudioRibbonTab.View ],
        [ StudioRibbonTab.Home, StudioRibbonTab.Insert ] )
    {
        Panes = [ "notes", "module-index", "module-sources" ]
    } )
{
    // #647. The saved module selection uses the stable ID even when the workspace label changes.
    [ Fact ]
    public void KeepsSelectionId() => AssertModuleId( "workspace.references" );
}
