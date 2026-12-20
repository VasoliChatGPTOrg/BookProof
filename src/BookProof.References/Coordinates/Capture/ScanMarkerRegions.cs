namespace Vipl.BookProof.References;

/// <summary>
/// Gives the markers read on pages that OCR recognized the rectangle of their evidence on the page image (#686, "scan rectangle
/// evidence"): the boxes of the words the exact text read stands in, joined. A rectangle is recorded only when that text stands at
/// exactly one place on the page, bounded by characters that are neither letters nor digits; a text that is repeated or not found gets
/// none rather than a guessed one. A page with a text layer of its own has no word boxes, so its markers get none either.
/// </summary>
public static class ScanMarkerRegions
{
    /// <summary>
    /// Fractions are kept to this many decimals: a ten-thousandth of a page is below one pixel of a page image at OCR resolution, and
    /// the stored rectangle stays short and the same for the same boxes.
    /// </summary>
    private const int FractionDigits = 4;

    /// <summary>
    /// The markers with the rectangle of their evidence where <paramref name="recognized"/> holds the page OCR read for their physical
    /// page (null for a page that kept its text layer or could not be read).
    /// </summary>
    public static ImmutableArray<ScanMarker> Locate( ImmutableArray<ScanMarker> markers, ImmutableArray<OcrPage?> recognized ) =>
    [
        .. markers.Select( marker => marker is { Evidence: { } evidence, PdfPage: >= 1 } && marker.PdfPage <= recognized.Length && recognized[ marker.PdfPage - 1 ] is { } page
            ? marker with
            {
                Region = Of( page, evidence )
            }
            : marker )
    ];

    /// <summary>The rectangle of the one place where <paramref name="evidence"/> stands on the page, or null when it stands at none or at several.</summary>
    public static ReferenceScanRegion? Of( OcrPage page, string evidence )
    {
        ArgumentNullException.ThrowIfNull( page );
        ArgumentNullException.ThrowIfNull( evidence );
        if ( evidence.Length == 0 || Places( page.Text, evidence ) is not [ var start ] )
            return null;

        // The page text is its words in order, each separated from the next by one space or line break.
        List<OcrWord> words = [];
        var position = 0;
        foreach ( var word in page.Words )
        {
            var at = page.Text.IndexOf( word.Text, position, StringComparison.Ordinal );
            if ( at < 0 )
                return null;

            position = at + word.Text.Length;
            if ( at < start + evidence.Length && position > start )
            {
                words.Add( word );
            }
        }

        if ( words.Count == 0 )
            return null;

        var left = Fraction( words.Min( word => word.Left ) );
        var top = Fraction( words.Min( word => word.Top ) );
        ReferenceScanRegion region = new( left,
            top,
            Extent( left, words.Max( word => word.Left + word.Width ) ),
            Extent( top, words.Max( word => word.Top + word.Height ) ) );
        return region.IsValid ? region : null;

        static double Extent( double from, double to ) => Math.Round( Fraction( to ) - from, FractionDigits );
    }

    /// <summary>Where <paramref name="evidence"/> starts in <paramref name="text"/> with no letter or digit directly before or after it.</summary>
    private static List<int> Places( string text, string evidence )
    {
        List<int> places = [];
        for ( var at = text.IndexOf( evidence, StringComparison.Ordinal ); at >= 0; at = text.IndexOf( evidence, at + 1, StringComparison.Ordinal ) )
        {
            var end = at + evidence.Length;
            if ( ( at == 0 || !char.IsLetterOrDigit( text[ at - 1 ] ) ) && ( end == text.Length || !char.IsLetterOrDigit( text[ end ] ) ) )
            {
                places.Add( at );
            }
        }

        return places;
    }

    /// <summary>A fraction of the page inside the page, to the kept number of decimals.</summary>
    private static double Fraction( double value ) => Math.Round( Math.Clamp( value, 0, 1 ), FractionDigits );
}
