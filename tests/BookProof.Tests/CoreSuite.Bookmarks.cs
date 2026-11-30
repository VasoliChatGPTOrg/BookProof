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
        } );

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
        } );
    }
}
