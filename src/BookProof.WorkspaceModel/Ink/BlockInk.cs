namespace Vipl.BookProof.WorkspaceModel;

/// <summary>
/// The strokes on one block or picture, as the reader sees them in the list of marks (#439). The place is where that block is now; ink whose block has
/// changed or is gone keeps the text it was drawn on, and the list is where it can still be found and removed.
/// </summary>
public sealed record BlockInk( BookmarkPlace Place, ImmutableArray<InkStroke> Strokes )
{
    private InkStroke First => Strokes[ 0 ];

    public BookSide Side => First.Side;

    public string Path => First.Path;

    /// <summary>The text of the block as the page shows it; a picture has none.</summary>
    public string Text => SourceText.Visible( First.Excerpt, 0, First.Excerpt.Length );

    /// <summary>All strokes by the block they stand on, in the order their blocks were first drawn on.</summary>
    public static ImmutableArray<BlockInk> Read( IEnumerable<InkStroke> strokes, Func<BookSide, string, string?> sourceOf ) =>
    [
        .. strokes
            .Select( stroke => ( Stroke: stroke, Place: ReadingInk.Resolve( stroke, sourceOf( stroke.Side, stroke.Path ) ) ) )
            .GroupBy( item => ( item.Stroke.Side, item.Stroke.Path, Block( item.Stroke, item.Place ) ) )
            .Select( block => new BlockInk( block.First().Place, [ .. block.Select( item => item.Stroke ) ] ) )
    ];

    private static ( int Offset, string? Lost ) Block( InkStroke stroke, BookmarkPlace place ) =>
        place.State == BookmarkState.Missing ? ( 0, stroke.Excerpt ) : ( place.Offset, null );
}
