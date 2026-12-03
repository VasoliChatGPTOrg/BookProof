using System.Text.RegularExpressions;

namespace Vipl.BookProof.Core;

/// <summary>
/// A named place in one book resource. Id is the stable identity; Offset and Length were the source range when the bookmark
/// was last placed, and Excerpt holds the marked text, or the text after the caret, used to find the range again after edits.
/// </summary>
public sealed record BookBookmark( string Id, BookSide Side, string Path, int Offset, int Length, string Label, string Excerpt )
{
    /// <summary>The name of the book the bookmark was placed in; older bookmarks have none.</summary>
    public string? Book { get; init; }
}

/// <summary>How a bookmark's text was found in the current source of its resource.</summary>
public enum BookmarkState
{
    /// <summary>The text is where the bookmark recorded it.</summary>
    Exact,

    /// <summary>The text moved and occurs once, so the bookmark follows it.</summary>
    Moved,

    /// <summary>The text moved and occurs several times; the occurrence nearest to the recorded place is offered.</summary>
    Ambiguous,

    /// <summary>The resource or the text is gone.</summary>
    Missing
}

/// <summary>Where a bookmark points now and how certain that is.</summary>
public readonly record struct BookmarkPlace( BookmarkState State, int Offset, int Length );

/// <summary>Creates, relocates and maintains the project's bookmarks.</summary>
public static partial class BookBookmarks
{
    /// <summary>Source characters after a caret bookmark that identify its place when no text is marked.</summary>
    public const int CaretExcerptLength = 32;

    /// <summary>Visible characters of a label derived from the bookmark's text.</summary>
    public const int LabelLength = 48;

    public static BookBookmark Create( BookSide side, string path, string source, int start, int end, string? label = null, string? book = null )
    {
        var ( offset, length ) = ( Math.Clamp( Math.Min( start, end ), 0, source.Length ), Math.Abs( end - start ) );
        length = Math.Min( length, source.Length - offset );
        var excerpt = source.Substring( offset, length > 0 ? length : Math.Min( CaretExcerptLength, source.Length - offset ) );
        return new( Guid.NewGuid().ToString( "N" ), side, path, offset, length, Label( label, excerpt, path ), excerpt )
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
    public static BookmarkPlace Resolve( BookBookmark bookmark, string? source ) => ResolveText( bookmark.Offset, bookmark.Length, bookmark.Excerpt, source );

    /// <summary>
    /// Finds recorded text in the current source of its resource: at its recorded offset, else at its only occurrence, else at the
    /// occurrence nearest to that offset, which is marked ambiguous. Bookmarks and reading annotations share this anchoring.
    /// </summary>
    public static BookmarkPlace ResolveText( int offset, int length, string excerpt, string? source )
    {
        if ( source is null )
            return new( BookmarkState.Missing, offset, length );
        if ( excerpt.Length == 0 )
            return new( offset <= source.Length ? BookmarkState.Exact : BookmarkState.Missing, offset, 0 );
        if ( offset + excerpt.Length <= source.Length && string.CompareOrdinal( source, offset, excerpt, 0, excerpt.Length ) == 0 )
            return new( BookmarkState.Exact, offset, length );

        int? nearest = null;
        var occurrences = 0;
        for ( var index = source.IndexOf( excerpt, StringComparison.Ordinal ); index >= 0; index = source.IndexOf( excerpt, index + 1, StringComparison.Ordinal ) )
        {
            occurrences ++;
            if ( nearest is not { } best || Math.Abs( index - offset ) < Math.Abs( best - offset ) )
            {
                nearest = index;
            }
        }

        return nearest is { } found
            ? new( occurrences == 1 ? BookmarkState.Moved : BookmarkState.Ambiguous, found, length )
            : new( BookmarkState.Missing, offset, length );
    }

    /// <summary>Gives a bookmark another name; an empty name returns to the one derived from its text.</summary>
    public static bool Relabel( List<BookBookmark> bookmarks, string id, string? label )
    {
        var index = bookmarks.FindIndex( bookmark => bookmark.Id == id );
        if ( index < 0 )
            return false;
        var bookmark = bookmarks[ index ];
        bookmarks[ index ] = bookmark with
        {
            Label = Label( label, bookmark.Excerpt, bookmark.Path )
        };
        return bookmarks[ index ] != bookmark;
    }

    /// <summary>Whether a bookmark's name, resource or text contains the filter; an empty filter matches every bookmark.</summary>
    public static bool Matches( BookBookmark bookmark, string? filter ) => string.IsNullOrWhiteSpace( filter ) ||
        new[] { bookmark.Label, bookmark.Path, bookmark.Excerpt }.Any( text => text.Contains( filter.Trim(), StringComparison.OrdinalIgnoreCase ) );

    /// <summary>Points the bookmarks of a renamed resource at its new path.</summary>
    public static void Rename( List<BookBookmark> bookmarks, BookSide side, string from, string to )
    {
        for ( var index = 0; index < bookmarks.Count; index ++ )
        {
            if ( bookmarks[ index ].Side == side && bookmarks[ index ].Path == from )
            {
                bookmarks[ index ] = bookmarks[ index ] with
                {
                    Path = to
                };
            }
        }
    }

    internal static List<BookBookmark> Restore( IEnumerable<BookBookmark>? bookmarks ) =>
        bookmarks?
            .Where( bookmark => bookmark is not null && !string.IsNullOrWhiteSpace( bookmark.Id ) && Enum.IsDefined( bookmark.Side ) &&
                !string.IsNullOrWhiteSpace( bookmark.Path ) && bookmark.Offset >= 0 && bookmark.Length >= 0 && bookmark.Excerpt is not null )
                .Select( bookmark => bookmark with
                {
                    Label = Label( bookmark.Label, bookmark.Excerpt, bookmark.Path )
                } )
                .DistinctBy( bookmark => bookmark.Id, StringComparer.Ordinal )
                .ToList() ?? [];

    private static string Label( string? label, string excerpt, string path )
    {
        if ( !string.IsNullOrWhiteSpace( label ) )
            return label.Trim();
        var text = string.Join( ' ', MarkupTags().Replace( excerpt, " " )
            .Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries ) );
        return text.Length == 0 ? System.IO.Path.GetFileName( path ) : text.Length <= LabelLength ? text : text[ .. LabelLength ] + "…";
    }

    [ GeneratedRegex( "<[^>]*>?" ) ]
    private static partial Regex MarkupTags();
}
