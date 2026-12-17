using Xunit;

namespace Vipl.BookProof.Projects.Tests;

public sealed partial class ProjectSuite
{
    // #650 and #437. Core owns resource renames and persisted bookmark validation.
    [ Fact( DisplayName = "Bookmarks follow a renamed resource and invalid saved bookmarks are dropped on restore" ) ]
    public void BookmarkTracking()
    {
        var state = new WorkspaceState();
        BookBookmark kept = new( "revision", BookSide.Revision, "a.xhtml", 0, 4, "a.xhtml", "<htm" );
        BookBookmark other = new( "original", BookSide.Original, "a.xhtml", 0, 4, "a.xhtml", "<htm" );
        state.Bookmarks.AddRange( [ kept, other ] );
        state.RenameResource( BookSide.Revision, "a.xhtml", "renamed.xhtml" );
        Assert.True( state.Bookmarks[ 0 ] == kept with
        {
            Path = "renamed.xhtml"
        }
            && state.Bookmarks[ 1 ] == other, "Rename did not follow only the renamed side's bookmarks" );
        var saved = new WorkspaceState
        {
            Bookmarks = [ state.Bookmarks[ 0 ], state.Bookmarks[ 0 ], kept with
            {
                Id = ""
            }, kept with
            {
                Offset = - 1
            }, other with
            {
                Label = " "
            }

            ]
        };
        var restored = WorkspaceState.Restore( saved, null, null, false ).Bookmarks;
        Assert.True( restored.Count == 2
            && restored[ 0 ] == state.Bookmarks[ 0 ]
            && restored[ 1 ].Label == "a.xhtml"
            && restored[ 1 ].Id == other.Id, "Restore kept an invalid or duplicate bookmark" );
    }
}
