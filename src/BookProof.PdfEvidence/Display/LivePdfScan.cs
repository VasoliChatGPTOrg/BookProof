using Avalonia.Media.Imaging;

namespace Vipl.BookProof.PdfEvidence;

/// <summary>
/// The scan shown in the workspace: page count, content identity and source path, and the render state and raster of
/// the displayed page. It owns the raster; a replaced raster is handed back so callers dispose it after the view
/// shows the new one.
/// </summary>
public sealed class LivePdfScan : IDisposable
{
    public int PageCount { get; private set; }

    public string? Identity { get; private set; }

    public string? SourcePath { get; set; }

    public bool Rendering { get; private set; }

    public string? RenderError { get; private set; }

    public int RenderedPage { get; private set; }

    public Bitmap? Raster { get; private set; }

    /// <summary>Each page's size at zoom 1, in the units of its rendered raster.</summary>
    public IReadOnlyList<Size> PageSizes { get; private set; } = [];

    public void Bind( int pageCount, string identity, string? sourcePath, IReadOnlyList<Size> pageSizes )
    {
        PageCount = pageCount;
        Identity = identity;
        SourcePath = sourcePath;
        PageSizes = pageSizes;
    }

    public void BeginRender()
    {
        Rendering = true;
        RenderError = null;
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

    public void FailRender( string message )
    {
        Rendering = false;
        RenderError = message;
    }

    /// <summary>Forgets the scan identity, page count and render state; the raster is released separately after the view detaches it.</summary>
    public void Clear()
    {
        PageSizes = [];
        Identity = null;
        RenderedPage = 0;
        PageCount = 0;
        Rendering = false;
        RenderError = null;
    }

    public void ReleaseRaster()
    {
        Raster?.Dispose();
        Raster = null;
    }

    public void Dispose() => ReleaseRaster();
}
