namespace Vipl.BookProof.PrintModel;

/// <summary>How many units the print preview shows at once: one, the two that face each other, or a grid of several.</summary>
public enum PrintPreviewArrangement
{
    Single, Facing, Multiple
}

/// <summary>What a unit of the print preview is: a page of the book, or one side of a printed sheet.</summary>
public enum PrintPreviewSurface
{
    Pages, Sheets
}

/// <summary>How the print preview is scaled: to show its units whole, at the size of the paper, or by a stated percentage of that size.</summary>
public enum PrintPreviewZoom
{
    FitPage, ActualSize, Custom
}

/// <summary>
/// What the print preview shows (#446): its arrangement, surface, scale and guides, and where it stands. It stands on a
/// page of the book and on a side of a sheet at once, so changing the surface keeps the place, and neither is a print
/// setting: the view never changes the profile, the layout or the sheets.
/// </summary>
/// <param name="Arrangement">How many units are shown at once.</param>
/// <param name="Surface">Whether the units are pages or sides of sheets.</param>
/// <param name="Zoom">How the units are scaled.</param>
/// <param name="ZoomPercent">The percentage of the paper's size a <see cref="PrintPreviewZoom.Custom"/> scale shows.</param>
/// <param name="Guides">Whether trim, bleed, margin and printable-area guides are drawn over the units.</param>
/// <param name="Page">The zero-based page of the book the view stands on.</param>
/// <param name="Side">The zero-based side, in printing order, the view stands on.</param>
public sealed record PrintPreviewView( PrintPreviewArrangement Arrangement, PrintPreviewSurface Surface, PrintPreviewZoom Zoom, decimal ZoomPercent, bool Guides, int Page, int Side )
{
    /// <summary>One page of the book, shown whole with its guides, from the first page.</summary>
    public static PrintPreviewView Default { get; } = new( PrintPreviewArrangement.Single, PrintPreviewSurface.Pages, PrintPreviewZoom.FitPage, PrintPreviewScale.ActualSizePercent, true, 0, 0 );

    /// <summary>
    /// Whether the print it is compared with stands beside the print (#591): the same units of both, at one scale and from
    /// one place, so that a change shows as the difference between the two.
    /// </summary>
    public bool Compare { get; init; }

    /// <summary>Whether what preparing the print changed in the book is listed below the units it shows in (#427).</summary>
    public bool Changes { get; init; }

    /// <summary>The unit the view stands on in its own surface.</summary>
    public int Unit => Surface == PrintPreviewSurface.Sheets ? Side : Page;
}

/// <summary>
/// The scale policy of the print preview. Actual size assumes that the display reports its density truthfully: a
/// device-independent pixel is taken as 1/96 inch, which a calibration factor corrects where a ruler says otherwise.
/// </summary>
public static class PrintPreviewScale
{
    public const decimal MinimumPercent = 10, MaximumPercent = 800, ActualSizePercent = 100;

    /// <summary>Device-independent pixels in one point at actual size on a display that reports 96 pixels to the inch.</summary>
    public const double PixelsPerPoint = 96.0 / 72;

    /// <summary>The stated percentages a zoom step moves between.</summary>
    private static ImmutableArray<decimal> Steps { get; } = [ 10, 25, 50, 75, 100, 125, 150, 200, 300, 400, 600, 800 ];

    /// <summary>A stated percentage within the limits of the preview.</summary>
    public static decimal Clamp( decimal percent ) => Math.Clamp( percent, MinimumPercent, MaximumPercent );

    /// <summary>The next stated percentage above, or below, the given one; the limit itself at either end.</summary>
    public static decimal Step( decimal percent, bool larger ) =>
        larger ? Steps.FirstOrDefault( step => step > percent, MaximumPercent ) : Steps.LastOrDefault( step => step < percent, MinimumPercent );

    /// <summary>
    /// The percentage of actual size the view shows its content at. Fitting shows the whole content inside the viewport,
    /// within the limits; without a viewport or content there is nothing to fit, and the content is shown at actual size.
    /// </summary>
    /// <param name="view">The view whose scale is asked.</param>
    /// <param name="contentWidthPoints">The width of everything shown at once, with the space around it.</param>
    /// <param name="contentHeightPoints">The height of everything shown at once, with the space around it.</param>
    /// <param name="viewportWidth">The width of the viewport, in device-independent pixels.</param>
    /// <param name="viewportHeight">The height of the viewport, in device-independent pixels.</param>
    /// <param name="calibration">Device-independent pixels the display really shows for one it reports; 1 where it is truthful.</param>
    public static decimal Percent( PrintPreviewView view, double contentWidthPoints, double contentHeightPoints, double viewportWidth, double viewportHeight, double calibration = 1 )
    {
        ArgumentNullException.ThrowIfNull( view );
        switch ( view.Zoom )
        {
            case PrintPreviewZoom.ActualSize:
                return ActualSizePercent;

            case PrintPreviewZoom.Custom:
                return Clamp( view.ZoomPercent );

            case PrintPreviewZoom.FitPage:
            default:
                break;
        }

        if ( contentWidthPoints <= 0 || contentHeightPoints <= 0 || viewportWidth <= 0 || viewportHeight <= 0 || calibration <= 0 )
            return ActualSizePercent;

        var actual = PixelsPerPoint * calibration;
        var fit = Math.Min( viewportWidth / ( contentWidthPoints * actual ), viewportHeight / ( contentHeightPoints * actual ) );
        return Clamp( ( decimal ) Math.Floor( fit * 1000 ) / 10 );
    }

    /// <summary>
    /// The most pixels one image of a unit may have, whatever the zoom asks for: 16 million pixels are 64 MiB of decoded
    /// image, about an A4 page at 400 dots per inch.
    /// </summary>
    public const long MaximumRasterPixels = 16_000_000;

    private const double PointsPerInch = 72;

    /// <summary>Device-independent pixels one point takes at a percentage of actual size.</summary>
    public static double PixelsPerPointAt( decimal percent, double calibration = 1 ) => PixelsPerPoint * calibration * ( double ) percent / 100;

    /// <summary>
    /// The resolution a unit's image is rendered at so that a zoomed unit stays sharp (#591). Up to the preview's own
    /// resolution every scale shares the images that are already made; beyond it the resolution doubles until it serves
    /// the screen, so that zooming step by step renders again only now and then, but never past the maximum resolution
    /// or <see cref="MaximumRasterPixels"/> for the unit.
    /// </summary>
    /// <param name="pixelsPerPoint">Device-independent pixels one point takes on the screen.</param>
    /// <param name="renderScaling">Physical pixels of the screen in one device-independent pixel.</param>
    /// <param name="previewDpi">The resolution of the preview's ordinary images and thumbnails.</param>
    /// <param name="maximumDpi">The highest resolution a unit is rendered at.</param>
    /// <param name="unitWidthPoints">The width of the unit.</param>
    /// <param name="unitHeightPoints">The height of the unit.</param>
    public static int RasterDpi( double pixelsPerPoint, double renderScaling, int previewDpi, int maximumDpi, double unitWidthPoints, double unitHeightPoints )
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero( previewDpi );
        var needed = pixelsPerPoint * renderScaling * PointsPerInch;
        if ( !double.IsFinite( needed ) || needed <= previewDpi || maximumDpi <= previewDpi )
            return previewDpi;

        var dpi = previewDpi;
        while ( dpi < needed && dpi < maximumDpi )
        {
            dpi = Math.Min( dpi * 2, maximumDpi );
        }

        var unitSquareInches = unitWidthPoints * unitHeightPoints / ( PointsPerInch * PointsPerInch );
        if ( unitSquareInches > 0 )
        {
            dpi = Math.Min( dpi, ( int ) Math.Floor( Math.Sqrt( MaximumRasterPixels / unitSquareInches ) ) );
        }

        return Math.Max( dpi, previewDpi );
    }
}
