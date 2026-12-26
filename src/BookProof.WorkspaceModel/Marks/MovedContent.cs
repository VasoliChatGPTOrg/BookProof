namespace Vipl.BookProof.WorkspaceModel;

/// <summary>
/// Content that an edit took from one resource to another, with the sources it stood and stands in (#463). A reader's mark in it goes along
/// and takes its text from the new source, so it holds even where the edit rewrote a link inside it.
/// </summary>
public sealed class MovedContent
{
    private readonly string _before;
    private readonly string _after;
    private readonly SourceCleanupPreview? _changes;

    private MovedContent( ResourceMove move, string before, string after, SourceCleanupPreview? changes )
    {
        Move = move;
        ( _before, _after, _changes ) = ( before, after, changes );
    }

    public ResourceMove Move { get; }

    /// <summary>Reads content that moved; null when nothing did.</summary>
    /// <param name="move">The move.</param>
    /// <param name="before">The source the content stood in.</param>
    /// <param name="book">The book as it is now.</param>
    /// <param name="ct">Stops the comparison of the two sources.</param>
    public static MovedContent? Read( ResourceMove? move, string before, Book book, CancellationToken ct )
    {
        if ( move is null )
            return null;
        if ( move.Renames )
            return new( move, "", "", null );
        var after = book.GetResourceSource( move.To.Path );
        return new( move,
            before,
            after,
            SourceOffsetMapping.Between( before.Substring( move.From.Start, move.From.Length ), after.Substring( move.To.Start, move.To.Length ), ct ) );
    }

    /// <summary>A resource that got another name; everything in it stands where it stood.</summary>
    internal static MovedContent Rename( string from, string to ) => new( ResourceMove.Rename( from, to ), "", "", null );

    /// <summary>The mark where its text is now. One whose text did not move, or is not found, stays as it is.</summary>
    internal TMark Follow<TMark>( BookSide side, TMark mark ) where TMark : ISourceMark<TMark>
    {
        if ( mark.Side != side || mark.Path != Move.From.Path )
            return mark;
        if ( _changes is null )
            return mark.At( Move.To.Path, mark.Offset, mark.Length, mark.Excerpt );
        var place = BookmarkPlace.ResolveText( mark.Offset, mark.Length, mark.Excerpt, _before );
        if ( place.State == BookmarkState.Missing || !Move.From.Holds( place.Offset, place.Offset + mark.Length ) )
            return mark;
        var start = Moved( place.Offset );
        return mark.At( Move.To.Path,
            start,
            Moved( place.Offset + mark.Length ) - start,
            _after[ start .. Moved( Math.Min( place.Offset + mark.Excerpt.Length, Move.From.End ) ) ] );

        int Moved( int offset ) => Move.To.Start + _changes.MapOffset( offset - Move.From.Start );
    }
}
