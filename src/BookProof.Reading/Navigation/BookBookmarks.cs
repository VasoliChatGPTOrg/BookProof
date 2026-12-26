namespace Vipl.BookProof.Reading;

/// <summary>Creates and locates reading bookmarks and handles their labels and filters.</summary>
public static class BookBookmarks
{
    /// <summary>Source characters after a caret bookmark that identify its place when no text is marked.</summary>
    public const int CaretExcerptLength = 32;

    public static BookBookmark Create( BookSide side, string path, string source, int start, int end, string? label = null, string? book = null )
    {
        var ( offset, length ) = ( Math.Clamp( Math.Min( start, end ), 0, source.Length ), Math.Abs( end - start ) );
        length = Math.Min( length, source.Length - offset );
        var excerpt = source.Substring( offset, length > 0 ? length : Math.Min( CaretExcerptLength, source.Length - offset ) );
        return new( Guid.NewGuid().ToString( "N" ), side, path, offset, length, BookBookmark.DisplayLabel( label, excerpt, path ), excerpt )
        {
            Book = book
        };
    }

    /// <summary>
    /// The bookmark's current range in <paramref name="source"/>: its recorded place while the excerpt is still there, otherwise
    /// the excerpt occurrence nearest to it, or null when the text is gone.
    /// </summary>
    public static ( int Offset, int Length )? Locate( BookBookmark bookmark, string source ) =>
        Resolve( bookmark, source ) is { State: not BookmarkState.Missing } place ? ( place.Offset, place.Length ) : null;

    /// <summary>
    /// Finds the bookmark's text in the current source and says how certain the place is. A missing resource is a null
    /// source. Nothing is changed: a stale or ambiguous bookmark stays as it was recorded.
    /// </summary>
    public static BookmarkPlace Resolve( BookBookmark bookmark, string? source ) => BookmarkPlace.ResolveText( bookmark.Offset, bookmark.Length, bookmark.Excerpt, source );

    /// <summary>Gives a bookmark another name; an empty name returns to the one derived from its text.</summary>
    public static bool Relabel( List<BookBookmark> bookmarks, string id, string? label )
    {
        var index = bookmarks.FindIndex( bookmark => bookmark.Id == id );
        if ( index < 0 )
            return false;
        var bookmark = bookmarks[ index ];
        bookmarks[ index ] = bookmark with
        {
            Label = BookBookmark.DisplayLabel( label, bookmark.Excerpt, bookmark.Path )
        };
        return bookmarks[ index ] != bookmark;
    }

    /// <summary>Whether a bookmark's name, resource or text contains the filter; an empty filter matches every bookmark.</summary>
    public static bool Matches( BookBookmark bookmark, string? filter ) => string.IsNullOrWhiteSpace( filter ) ||
        new[] { bookmark.Label, bookmark.Path, bookmark.Excerpt }.Any( text => text.Contains( filter.Trim(), StringComparison.OrdinalIgnoreCase ) );
}
