using System.Text.RegularExpressions;

namespace Vipl.BookProof.WorkspaceModel;

/// <summary>
/// A named place in one book resource. Id is the stable identity; Offset and Length were the source range when the bookmark
/// was last placed, and Excerpt holds the marked text, or the text after the caret, used to find the range again after edits.
/// </summary>
public sealed partial record BookBookmark( string Id, BookSide Side, string Path, int Offset, int Length, string Label, string Excerpt ) : ISourceMark<BookBookmark>
{
    /// <summary>The name of the book the bookmark was placed in; older bookmarks have none.</summary>
    public string? Book { get; init; }

    public string? Current { get; init; }

    /// <summary>Visible characters of a label derived from the bookmark's text.</summary>
    private const int LabelLength = 48;

    public static string DisplayLabel( string? label, string excerpt, string path )
    {
        if ( !string.IsNullOrWhiteSpace( label ) )
            return label.Trim();
        var text = string.Join( ' ', MarkupTags().Replace( excerpt, " " )
            .Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries ) );
        return text.Length == 0 ? System.IO.Path.GetFileName( path ) : text.Length <= LabelLength ? text : text[ .. LabelLength ] + "…";
    }

    public BookBookmark At( string path, int offset, int length, string excerpt ) => this with
    {
        Path = path,
        Offset = offset,
        Length = length,
        Excerpt = excerpt
    };

    public BookBookmark Reads( string? current ) => this with
    {
        Current = current
    };

    [ GeneratedRegex( "<[^>]*>?" ) ]
    private static partial Regex MarkupTags();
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
public readonly record struct BookmarkPlace( BookmarkState State, int Offset, int Length )
{
    /// <summary>Finds a mark by the text that stands there since its last correction, and by the text that was marked when that is gone.</summary>
    public static BookmarkPlace Resolve<TMark>( TMark mark, string? source ) where TMark : ISourceMark<TMark>
    {
        if ( mark.Current is "" )
            return new( BookmarkState.Missing, mark.Offset, mark.Length );
        var place = ResolveText( mark.Offset, mark.Length, mark.Current ?? mark.Excerpt, source );
        return mark.Current is null || place.State != BookmarkState.Missing
            ? place
            : ResolveText( mark.Offset, mark.Length == 0 ? 0 : mark.Excerpt.Length, mark.Excerpt, source );
    }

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
}

internal static class BookmarkStorage
{
    internal static List<BookBookmark> Restore( IEnumerable<BookBookmark>? bookmarks ) =>
        bookmarks?
            .Where( bookmark => !string.IsNullOrWhiteSpace( bookmark.Id ) && Enum.IsDefined( bookmark.Side ) &&
                                !string.IsNullOrWhiteSpace( bookmark.Path ) && bookmark is { Offset: >= 0, Length: >= 0 } )
                .Select( bookmark => bookmark with
                {
                    Label = BookBookmark.DisplayLabel( bookmark.Label, bookmark.Excerpt, bookmark.Path )
                } )
                .DistinctBy( bookmark => bookmark.Id, StringComparer.Ordinal )
                .ToList() ?? [];
}
