namespace Vipl.BookProof.References;

/// <summary>
/// Measures runs of a scan's own text on their pages (#686): for each run, given as its page from 1, where it starts in that page's text
/// and the run itself, the rectangle it stands in as fractions of the page, or null where that is not known.
/// </summary>
public delegate Task<ImmutableArray<ReferenceScanRegion?>> ScanTextMeasure( ImmutableArray<( int Page, int Start, string Text )> runs, CancellationToken ct );

/// <summary>
/// Gives the markers read on a scan the rectangle of their evidence on the page (#686, "scan rectangle evidence"). On a page that OCR
/// recognized it is the boxes of the words the exact text read stands in, joined; on a page with a text layer of its own it is what the
/// scan's reader measures for that run of the page's text. A rectangle is recorded only when the text read stands at exactly one place
/// on the page, bounded by characters that are neither letters nor digits; a text that is repeated or not found gets none rather than a
/// guessed one.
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

        return Between( words.Min( word => word.Left ),
            words.Min( word => word.Top ),
            words.Max( word => word.Left + word.Width ),
            words.Max( word => word.Top + word.Height ) );
    }

    /// <summary>
    /// The markers with the rectangle of their evidence on pages that have a text layer of their own: each marker that has none yet and
    /// whose evidence stands at exactly one place of its page in <paramref name="text"/> gets what <paramref name="measure"/> answers
    /// for that run. A run it does not measure, or an answer that is not one rectangle for each run, leaves the marker as it is.
    /// </summary>
    public static async Task<ImmutableArray<ScanMarker>> LocateInTextAsync( ImmutableArray<ScanMarker> markers, PdfTextLayer text, ScanTextMeasure measure, CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( text );
        ArgumentNullException.ThrowIfNull( measure );
        var runs = markers
            .Select( ( marker, index ) => ( Index: index, Run: TextRun( marker, text ) ) )
            .Where( item => item.Run is not null )
            .ToImmutableArray();
        if ( runs.IsEmpty )
            return markers;

        var measured = await measure( [ .. runs.Select( item => item.Run!.Value ) ], ct );
        if ( measured.IsDefault || measured.Length != runs.Length )
            return markers;

        var located = markers.ToBuilder();
        for ( var index = 0; index < runs.Length; index ++ )
        {
            if ( measured[ index ] is { } region && Between( region.Left, region.Top, region.Left + region.Width, region.Top + region.Height ) is { } kept )
            {
                located[ runs[ index ].Index ] = markers[ runs[ index ].Index ] with
                {
                    Region = kept
                };
            }
        }

        return located.ToImmutable();
    }

    /// <summary>The one place where the evidence of a marker without a rectangle stands in its page's own text, or null.</summary>
    private static ( int Page, int Start, string Text )? TextRun( ScanMarker marker, PdfTextLayer text ) =>
        marker is { Region: null, Evidence: { Length: > 0 } evidence, PdfPage: >= 1 } && marker.PdfPage <= text.Pages.Length && Places( text.Pages[ marker.PdfPage - 1 ], evidence ) is [ var start ]
            ? ( marker.PdfPage, start, evidence )
            : null;

    /// <summary>The rectangle between these edges inside the page, to the kept number of decimals, or null when nothing of it is left.</summary>
    private static ReferenceScanRegion? Between( double left, double top, double right, double bottom )
    {
        var keptLeft = Fraction( left );
        var keptTop = Fraction( top );
        ReferenceScanRegion region = new( keptLeft, keptTop, Extent( keptLeft, right ), Extent( keptTop, bottom ) );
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
