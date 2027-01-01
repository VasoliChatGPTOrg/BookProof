using Avalonia.Media.Imaging;

namespace Vipl.BookProof.PdfEvidence;

/// <summary>
/// The scan shown in the workspace: page count, content identity and source path, and the render state and raster of
/// the displayed page. It owns the raster; a replaced raster is handed back so callers dispose it after the view
/// shows the new one.
/// </summary>
public sealed class LivePdfScan : IDisposable
{
    private PdfSourceInfo? _source;

    public int PageCount => PageSizes.Length;

    public string? Identity => _source?.Identity;

    public string? SourcePath { get; set; }

    public bool Rendering { get; private set; }

    public string? RenderError { get; private set; }

    /// <summary>A stopped render offers retry without presenting cancellation as a decoding error.</summary>
    public bool CanRetry { get; private set; }

    public int RenderedPage { get; private set; }

    public Bitmap? Raster { get; private set; }

    /// <summary>Each page's size at zoom 1, in the units of its rendered raster.</summary>
    public ImmutableArray<Size> PageSizes => _source?.PageSizes ?? [];

    public void Bind( PdfSourceInfo source, string? sourcePath )
    {
        _source = source;
        SourcePath = sourcePath;
    }

    public void BeginRender()
    {
        Rendering = true;
        RenderError = null;
        CanRetry = false;
    }

    /// <summary>Records the displayed page and returns the previous raster for disposal once the view no longer shows it.</summary>
    public Bitmap? Show( int page, Bitmap raster )
    {
        var previous = Raster;
        RenderedPage = page;
        Raster = raster;
        return previous;
    }

    public void CompleteRender() => Rendering = false;

    public void StopRender( string? message = null )
    {
        CanRetry = true;
        Rendering = false;
        RenderError = message;
    }

    /// <summary>Forgets the scan identity, page count and render state; the raster is released separately after the view detaches it.</summary>
    public void Clear()
    {
        _source = null;
        RenderedPage = 0;
        Rendering = false;
        RenderError = null;
        CanRetry = false;
    }

    public void ReleaseRaster()
    {
        Raster?.Dispose();
        Raster = null;
    }

    public void Dispose() => ReleaseRaster();
}
