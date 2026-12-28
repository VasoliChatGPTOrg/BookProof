using Vipl.BookProof.Workspaces.TestFixtures;
using Xunit;

namespace Vipl.BookProof.Workspaces.References.Tests;

// #709 promotes Insert beside References and shares Home. #421 and #467 open the workspace with the notes, the
// index and the sources of the book, as the approved mock-up shows.
public sealed class ReferencesTests() : WorkspaceTests( new ReferencesWorkspaceModule(),
    new( WorkspaceKind.References, WorkMode.Edit, StudioRibbonTab.References,
        [ StudioRibbonTab.Home, StudioRibbonTab.References, StudioRibbonTab.Insert, StudioRibbonTab.View ],
        [] )
    {
        Panes = [ "notes", "module-index", "module-sources" ]
    } )
{
    // #647, #675. Reopening a saved References session must not reset it to Edit.
    [ Fact ]
    public void RestoresReferencesFromSavedMode() => AssertSavedWorkspace();
}
