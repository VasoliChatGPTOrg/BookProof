namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private const string BookmarkSource = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Marks</title></head><body><p>First mark</p><p>Second mark</p></body></html>";

    private async Task BookmarkChecks()
    {
        await Test( "A bookmark keeps its identity, finds its text again after earlier edits and reports text that is gone",
            () =>
            {
                var start = BookmarkSource.IndexOf( "Second", StringComparison.Ordinal );
                var bookmark = BookBookmarks.Create( BookSide.Revision, "a.xhtml", BookmarkSource, start + 6, start );
                Check( bookmark is { Offset: var offset, Length: 6, Excerpt: "Second", Label: "Second" } && offset == start && bookmark.Id.Length > 0,
                    "The bookmark did not record the selected range" );
                Check( BookBookmarks.Locate( bookmark, BookmarkSource ) == ( start, 6 ), "An unchanged source moved the bookmark" );
                var edited = BookmarkSource.Replace( "First mark", "A much longer first mark" );
                Check( BookBookmarks.Locate( bookmark, edited ) == ( edited.IndexOf( "Second", StringComparison.Ordinal ), 6 ), "The bookmark did not follow its text" );
                Check( BookBookmarks.Locate( bookmark, BookmarkSource.Replace( "Second", "Other" ) ) is null, "Removed text was still located" );

                var caret = BookBookmarks.Create( BookSide.Original, "a.xhtml", BookmarkSource, start, start );
                Check( caret.Length == 0 && caret.Excerpt == BookmarkSource[ start .. Math.Min( BookmarkSource.Length, start + BookBookmarks.CaretExcerptLength ) ] && caret.Label.StartsWith( "Second mark", StringComparison.Ordinal ),
                    "A caret bookmark had no identifying text: " + caret.Label );
                return Task.CompletedTask;
            } ).ConfigureAwait(false);

        await Test( "Bookmarks follow a renamed resource and invalid saved bookmarks are dropped on restore",
            () =>
            {
                var state = new WorkspaceState();
                var kept = BookBookmarks.Create( BookSide.Revision, "a.xhtml", BookmarkSource, 0, 4 );
                var other = BookBookmarks.Create( BookSide.Original, "a.xhtml", BookmarkSource, 0, 4 );
                state.Bookmarks.AddRange( [ kept, other ] );
                state.RenameResource( BookSide.Revision, "a.xhtml", "renamed.xhtml" );
                Check( state.Bookmarks[ 0 ] == kept with
                {
                    Path = "renamed.xhtml"
                } && state.Bookmarks[ 1 ] == other, "Rename did not follow only the renamed side's bookmarks" );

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
                    } ]
                };
                var restored = WorkspaceState.Restore( saved, null, null, false ).Bookmarks;
                Check( restored.Count == 2 && restored[ 0 ] == state.Bookmarks[ 0 ] && restored[ 1 ].Label == "a.xhtml" && restored[ 1 ].Id == other.Id,
                    "Restore kept an invalid or duplicate bookmark" );
                return Task.CompletedTask;
            } ).ConfigureAwait(false);

        // Issue #437: bookmarks name moved, ambiguous or missing text without rewriting the bookmark and show reading
        // progress; this protects those states, relabelling in place and progress that follows the documents.
        await Test( "A bookmark names whether its text is in place, moved, ambiguous or gone, is relabelled without moving and reading progress follows the documents",
            () =>
            {
                var start = BookmarkSource.IndexOf( "Second", StringComparison.Ordinal );
                var bookmark = BookBookmarks.Create( BookSide.Revision, "a.xhtml", BookmarkSource, start, start + 6, book: "first.epub" );
                Check( bookmark.Book == "first.epub" && BookBookmarks.Resolve( bookmark, BookmarkSource ) == new BookmarkPlace( BookmarkState.Exact, start, 6 ), "An unchanged source is not exact" );
                const string moved = "<!-- note -->" + BookmarkSource;
                Check( BookBookmarks.Resolve( bookmark, moved ) == new BookmarkPlace( BookmarkState.Moved, start + 13, 6 ), "A single moved occurrence was not followed" );
                var doubled = BookmarkSource.Replace( "First mark", "Second and first mark" );
                var place = BookBookmarks.Resolve( bookmark, doubled );
                Check( place.State == BookmarkState.Ambiguous && doubled.Substring( place.Offset, 6 ) == "Second" && BookBookmarks.Locate( bookmark, doubled ) == ( place.Offset, 6 ),
                    "Several occurrences were not reported as ambiguous with the nearest one" );
                Check( BookBookmarks.Resolve( bookmark, "<p>Other</p>" ).State == BookmarkState.Missing && BookBookmarks.Resolve( bookmark, null ).State == BookmarkState.Missing
                    && BookBookmarks.Locate( bookmark, "<p>Other</p>" ) is null,
                    "Missing text or a missing resource was located" );

                List<BookBookmark> bookmarks = [ bookmark ];
                Check( BookBookmarks.Relabel( bookmarks, bookmark.Id, "  Named  " ) && bookmarks[ 0 ] == bookmark with
                    {
                        Label = "Named"
                    } && !BookBookmarks.Relabel( bookmarks, bookmark.Id, "Named" ) && !BookBookmarks.Relabel( bookmarks, "unknown", "Other" ),
                    "Relabelling changed more than the name" );
                Check( BookBookmarks.Relabel( bookmarks, bookmark.Id, " " ) && bookmarks[ 0 ].Label == "Second", "An empty name did not return to the bookmarked text" );
                Check( BookBookmarks.Matches( bookmark, null ) && BookBookmarks.Matches( bookmark, " SECOND " ) && BookBookmarks.Matches( bookmark, "a.xhtml" ) && !BookBookmarks.Matches( bookmark, "third" ),
                    "The filter does not match name, resource and text without case" );

                ( string Path, int Length )[] spine = [ ( "a.xhtml", 100 ), ( "b.xhtml", 300 ) ];
                Check( ReadingProgress.Fraction( spine, "a.xhtml", 0 ) == 0 && ReadingProgress.Fraction( spine, "b.xhtml", 100 ) == .5 && ReadingProgress.Fraction( spine, "b.xhtml", 900 ) == 1
                       && ReadingProgress.Fraction( spine, "style.css", 0 ) is null && ReadingProgress.Fraction( [], "a.xhtml", 0 ) is null,
                    "Progress is not measured in the documents of the reading order" );
                Check( ReadingProgress.Percent( .999 ) == 99 && ReadingProgress.Percent( 1 ) == 100 && ReadingProgress.Percent( 0 ) == 0, "Only the end of the book may read as one hundred percent" );
                return Task.CompletedTask;
            } ).ConfigureAwait(false);
    }
}
