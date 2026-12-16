namespace Vipl.BookProof.PdfEvidence;

/// <summary>Zoom of the displayed scan: fitting keeps an inset and a usable minimum extent, and manual steps stay within the view bounds.</summary>
public static class PdfZoom
{
    public static ModuleCapability Capability { get; } = new( "pdf-zoom" );

    private const double Step = .25;

    /// <summary>The zoom that fits the raster's width, or its whole page, into the viewport.</summary>
    public static double Fit( bool wholePage, Size viewport, Size raster, double minimumExtent, double inset )
    {
        var width = Scale( viewport.Width, raster.Width );
        return wholePage ? Math.Min( width, Scale( viewport.Height, raster.Height ) ) : width;
        double Scale( double available, double extent ) => Math.Max( minimumExtent, available - inset ) / extent;
    }

    /// <summary>The zoom one manual step in or out from the current zoom.</summary>
    public static double Stepped( double zoom, bool zoomIn ) => PdfViewState.NormalizeZoom( zoom + ( zoomIn ? Step : - Step ) );
}
