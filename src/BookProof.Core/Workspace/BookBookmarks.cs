using System.Text.RegularExpressions;

namespace BookProof.Core;

/// <summary>
/// A named place in one book resource. Id is the stable identity; Offset and Length were the source range when the bookmark
/// was last placed, and Excerpt holds the marked text, or the text after the caret, used to find the range again after edits.
/// </summary>
public sealed record BookBookmark( string Id, BookSide Side, string Path, int Offset, int Length, string Label, string Excerpt );

/// <summary>Creates, relocates and maintains the project's bookmarks.</summary>
public static partial class BookBookmarks
{
    /// <summary>Source characters after a caret bookmark that identify its place when no text is marked.</summary>
    public const int CaretExcerptLength = 32;

    /// <summary>Visible characters of a label derived from the bookmark's text.</summary>
    public const int LabelLength = 48;

    public static BookBookmark Create( BookSide side, string path, string source, int start, int end, string? label = null )
    {
        var ( offset, length ) = ( Math.Clamp( Math.Min( start, end ), 0, source.Length ), Math.Abs( end - start ) );
        length = Math.Min( length, source.Length - offset );
        var excerpt = source.Substring( offset, length > 0 ? length : Math.Min( CaretExcerptLength, source.Length - offset ) );
        return new( Guid.NewGuid().ToString( "N" ), side, path, offset, length, Label( label, excerpt, path ), excerpt );
    }

    /// <summary>
    /// The bookmark's current range in <paramref name="source"/>: its recorded place while the excerpt is still there, otherwise
    /// the excerpt occurrence nearest to it, or null when the text is gone.
    /// </summary>
    public static ( int Offset, int Length )? Locate( BookBookmark bookmark, string source )
    {
        if ( bookmark.Excerpt.Length == 0 )
        {
            return bookmark.Offset <= source.Length ? ( bookmark.Offset, 0 ) : null;
        }

        if ( bookmark.Offset + bookmark.Excerpt.Length <= source.Length &&
            string.CompareOrdinal( source, bookmark.Offset, bookmark.Excerpt, 0, bookmark.Excerpt.Length ) == 0 )
        {
            return ( bookmark.Offset, bookmark.Length );
        }

        int? nearest = null;
        for ( var index = source.IndexOf( bookmark.Excerpt, StringComparison.Ordinal ); index >= 0;
            index = source.IndexOf( bookmark.Excerpt, index + 1, StringComparison.Ordinal ) )
        {
            if ( nearest is not { } best || Math.Abs( index - bookmark.Offset ) < Math.Abs( best - bookmark.Offset ) )
            {
                nearest = index;
            }
        }

        return nearest is { } found ? ( found, bookmark.Length ) : null;
    }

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
