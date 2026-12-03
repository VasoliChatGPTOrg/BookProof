namespace Vipl.BookProof.Core;

/// <summary>
/// How far a place is through a book, measured in the book's own documents: the source length of the documents before
/// the place plus the offset inside its document, over the length of all documents in reading order.
/// </summary>
public static class ReadingProgress
{
    /// <summary>
    /// The fraction of the reading order before the place, or null when the resource is not in the reading order or the
    /// book has no text. <paramref name="spine"/> lists each document's path and current source length in reading order.
    /// </summary>
    public static double? Fraction( IReadOnlyList<( string Path, int Length )> spine, string path, int offset )
    {
        long before = 0;
        long total = 0;
        long? place = null;
        foreach ( var ( document, length ) in spine )
        {
            if ( place is null && document == path )
            {
                place = before + Math.Clamp( offset, 0, length );
            }

            before += length;
            total += length;
        }

        return place is { } reached && total > 0 ? ( double ) reached / total : null;
    }

    /// <summary>The whole percent a fraction is shown as; only the end of the book reads as one hundred.</summary>
    public static int Percent( double fraction ) => fraction >= 1 ? 100 : Math.Clamp( ( int ) Math.Floor( fraction * 100 ), 0, 99 );
}
