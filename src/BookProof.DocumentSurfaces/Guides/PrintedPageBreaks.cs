using AngleSharp.Dom;

namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>A printed page marker of a document: the block its text falls in, the offset in that block's text, and its label.</summary>
public sealed record PrintedBreak( int BlockIndex, int TextOffset, string Label );

/// <summary>
/// Finds where a document's own printed page markers fall in its Design blocks. Only markers the book contains count: a
/// document without them has no printed breaks. A marker inside a block stands at the offset of the text before it; a marker
/// between blocks opens the next block.
/// </summary>
public static class PrintedPageBreaks
{
    public static IReadOnlyList<PrintedBreak> Of( DesignDocument model )
    {
        var blocks = new Dictionary<IElement, int>( ReferenceEqualityComparer.Instance );
        for ( var index = 0; index < model.Blocks.Count; index ++ )
        {
            blocks[ model.Blocks[ index ] ] = index;
        }

        var breaks = new List<PrintedBreak>();
        foreach ( var marker in model.Document.All.Where( Semantics.IsPage ) )
        {
            if ( marker.Ancestors<IElement>().FirstOrDefault( blocks.ContainsKey ) is { } block )
            {
                breaks.Add( new( blocks[ block ], TextBefore( block, marker ), Semantics.PageLabel( marker ) ) );
            }
            else if ( model.Blocks.FirstOrDefault( candidate => Follows( marker, candidate ) ) is { } next )
            {
                breaks.Add( new( blocks[ next ], 0, Semantics.PageLabel( marker ) ) );
            }
        }

        return breaks;
    }

    /// <summary>The length of the block's text that precedes the marker in document order.</summary>
    private static int TextBefore( IElement block, IElement marker ) => DesignDocument.TextNodes( block )
        .TakeWhile( text => Follows( text, marker ) )
        .Sum( text => text.Data.Length );

    private static bool Follows( INode first, INode second ) => ( first.CompareDocumentPosition( second ) & DocumentPositions.Following ) != 0;
}
