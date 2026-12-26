namespace Vipl.BookProof.WorkspaceModel;

/// <summary>
/// One edit of a text resource, for the reader's marks in it (#437, #438). A mark that its own text still leads to the right place stays as it
/// was recorded. The others are the marks on repeated words, whose nearest occurrence is another one now, and the marks whose words were corrected.
/// </summary>
public sealed class EditedText( string before, string after )
{
    /// <summary>A mark keeps its place while at least one of this many of its characters is left; replaced words are another passage.</summary>
    private const int KeptShare = 2;

    private readonly Lazy<SourceCleanupPreview> _edit = new( () => SourceOffsetMapping.Between( before, after, CancellationToken.None ) );

    internal TMark Follow<TMark>( TMark mark ) where TMark : ISourceMark<TMark>
    {
        if ( mark.Current is "" )
            return Found( mark );

        var text = mark.Current ?? mark.Excerpt;
        var place = BookmarkPlace.Resolve( mark, before );
        if ( text.Length == 0 || place.State == BookmarkState.Missing || place.State != BookmarkState.Exact && Holds( mark.Offset, text ) )
            return mark;

        var ( start, end ) = ( Start( place.Offset ), End( place.Offset + text.Length ) );
        if ( Kept( place.Offset, place.Offset + text.Length ) * KeptShare < text.Length )
            return BookmarkPlace.Resolve( mark, after ).State == BookmarkState.Missing ? mark : mark.At( mark.Path, start, mark.Length, mark.Excerpt, "" );

        return Again( mark, start, end ) is { } marked ? Placed( mark, marked, null ) : Placed( mark, start, after[ start .. end ] );
    }

    /// <summary>The mark on <paramref name="current"/>, or as it was recorded when that leads to the same place.</summary>
    private TMark Placed<TMark>( TMark mark, int offset, string? current ) where TMark : ISourceMark<TMark>
    {
        var text = current is null || current == mark.Excerpt ? mark.Excerpt : current;
        var place = BookmarkPlace.Resolve( mark, after );
        return place.State != BookmarkState.Missing && place.Offset == offset && text == ( mark.Current ?? mark.Excerpt )
            ? mark
            : mark.At( mark.Path, offset, mark.Length == 0 ? 0 : text.Length, mark.Excerpt, text == mark.Excerpt ? null : text );
    }

    /// <summary>A mark whose text was deleted is found again when the text comes back at its place, as Undo brings it.</summary>
    private TMark Found<TMark>( TMark mark ) where TMark : ISourceMark<TMark>
    {
        var offset = Start( mark.Offset );
        if ( Again( mark, offset, offset ) is { } start && Wrote( start, start + mark.Excerpt.Length ) )
            return mark.At( mark.Path, start, mark.Length == 0 ? 0 : mark.Excerpt.Length, mark.Excerpt );

        return offset == mark.Offset ? mark : mark.At( mark.Path, offset, mark.Length, mark.Excerpt, "" );
    }

    /// <summary>Where the marked words stand around a range of the new text; null when they do not.</summary>
    private int? Again<TMark>( TMark mark, int start, int end ) where TMark : ISourceMark<TMark>
    {
        var from = Math.Max( 0, end - mark.Excerpt.Length );
        var to = Math.Min( after.Length, start + mark.Excerpt.Length );
        var found = from < to ? after.IndexOf( mark.Excerpt, from, to - from, StringComparison.Ordinal ) : - 1;
        return found < 0 ? null : found;
    }

    private bool Holds( int offset, string text ) => offset + text.Length <= after.Length && string.CompareOrdinal( after, offset, text, 0, text.Length ) == 0;

    private int Start( int offset ) => _edit.Value.MapOffset( offset );

    /// <summary>The end of a mark follows its last character, so text that is typed after the mark does not join it.</summary>
    private int End( int offset )
    {
        var delta = 0;
        foreach ( var change in _edit.Value.Changes )
        {
            if ( offset <= change.Start )
                break;
            if ( offset < change.Start + change.Length )
                return change.Start + delta + Math.Min( offset - change.Start, change.After.Length );
            delta += change.After.Length - change.Length;
        }

        return offset + delta;
    }

    /// <summary>Whether the edit put any of the characters in a range of the new text there.</summary>
    private bool Wrote( int start, int end )
    {
        var delta = 0;
        foreach ( var change in _edit.Value.Changes )
        {
            var written = change.Start + delta;
            if ( written < end && start < written + change.After.Length )
                return true;
            delta += change.After.Length - change.Length;
        }

        return false;
    }

    /// <summary>The characters of a range of the old text that the edit left.</summary>
    private int Kept( int start, int end ) => end - start - _edit.Value.Changes.Sum( change =>
        Math.Max( 0, Math.Min( end, change.Start + change.Length ) - Math.Max( start, change.Start ) ) );
}
