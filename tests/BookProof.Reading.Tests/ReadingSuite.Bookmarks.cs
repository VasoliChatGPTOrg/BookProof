using Vipl.BookProof.Core;
using Xunit;

namespace Vipl.BookProof.Reading.Tests;

public sealed partial class ReadingSuite
{
    private const string BookmarkSource = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Marks</title></head><body><p>First mark</p><p>Second mark</p></body></html>";
    // #437 and #655. Preserve caret excerpts and selection identity across source edits.
    [ Fact( DisplayName = "A bookmark keeps its identity, finds its text again after earlier edits and reports text that is gone" ) ]
    public void BookmarkIdentity()
    {
        var start = BookmarkSource.IndexOf( "Second", StringComparison.Ordinal );
        var bookmark = BookBookmarks.Create( BookSide.Revision, "a.xhtml", BookmarkSource, start + 6, start );
        Assert.True( bookmark is { Offset: var offset, Length: 6, Excerpt: "Second", Label: "Second" }
            && offset == start
            && bookmark.Id.Length > 0, "The bookmark did not record the selected range" );
        Assert.True( BookBookmarks.Locate( bookmark, BookmarkSource ) == ( start, 6 ), "An unchanged source moved the bookmark" );
        var edited = BookmarkSource.Replace( "First mark", "A much longer first mark" );
        Assert.True( BookBookmarks.Locate( bookmark, edited ) == ( edited.IndexOf( "Second", StringComparison.Ordinal ), 6 ), "The bookmark did not follow its text" );
        Assert.True( BookBookmarks.Locate( bookmark, BookmarkSource.Replace( "Second", "Other" ) ) is null, "Removed text was still located" );
        var caret = BookBookmarks.Create( BookSide.Original, "a.xhtml", BookmarkSource, start, start );
        Assert.True( caret.Length == 0
            && caret.Excerpt == BookmarkSource[ start .. Math.Min( BookmarkSource.Length, start + BookBookmarks.CaretExcerptLength ) ]
            && caret.Label.StartsWith( "Second mark", StringComparison.Ordinal ),
            "A caret bookmark had no identifying text: " + caret.Label );
    }

    // Issue #437: bookmarks name moved, ambiguous or missing text without rewriting the bookmark and show reading
    // progress; this protects those states, relabelling in place and the original location. ReadingSuite checks progress.
    [ Fact( DisplayName = "A bookmark names whether its text is in place, moved, ambiguous or gone, is relabelled without moving" ) ]
    public void BookmarkLocation()
    {
        var start = BookmarkSource.IndexOf( "Second", StringComparison.Ordinal );
        var bookmark = BookBookmarks.Create( BookSide.Revision, "a.xhtml", BookmarkSource, start, start + 6, book: "first.epub" );
        Assert.True( bookmark.Book == "first.epub"
            && BookBookmarks.Resolve( bookmark, BookmarkSource ) == new BookmarkPlace( BookmarkState.Exact, start, 6 ), "An unchanged source is not exact" );
        const string moved = "<!-- note -->" + BookmarkSource;
        Assert.True( BookBookmarks.Resolve( bookmark, moved ) == new BookmarkPlace( BookmarkState.Moved, start + 13, 6 ), "A single moved occurrence was not followed" );
        var doubled = BookmarkSource.Replace( "First mark", "Second and first mark" );
        var place = BookBookmarks.Resolve( bookmark, doubled );
        Assert.True( place.State == BookmarkState.Ambiguous
            && doubled.Substring( place.Offset, 6 ) == "Second"
            && BookBookmarks.Locate( bookmark, doubled ) == ( place.Offset, 6 ), "Several occurrences were not reported as ambiguous with the nearest one" );
        Assert.True( BookBookmarks.Resolve( bookmark, "<p>Other</p>" ).State == BookmarkState.Missing
            && BookBookmarks.Resolve( bookmark, null ).State == BookmarkState.Missing
            && BookBookmarks.Locate( bookmark, "<p>Other</p>" ) is null,
            "Missing text or a missing resource was located" );
        List<BookBookmark> bookmarks = [ bookmark ];
        Assert.True( BookBookmarks.Relabel( bookmarks, bookmark.Id, "  Named  " )
            && bookmarks[ 0 ] == bookmark with
            {
                Label = "Named"
            }
            && !BookBookmarks.Relabel( bookmarks, bookmark.Id, "Named" )
            && !BookBookmarks.Relabel( bookmarks, "unknown", "Other" ),
            "Relabelling changed more than the name" );
        Assert.True( BookBookmarks.Relabel( bookmarks, bookmark.Id, " " )
            && bookmarks[ 0 ].Label == "Second", "An empty name did not return to the bookmarked text" );
        Assert.True( BookBookmarks.Matches( bookmark, null )
            && BookBookmarks.Matches( bookmark, " SECOND " )
            && BookBookmarks.Matches( bookmark, "a.xhtml" )
            && !BookBookmarks.Matches( bookmark, "third" ), "The filter does not match name, resource and text without case" );
    }
}
