using Avalonia.Media.Imaging;

namespace Vipl.BookProof.App.Pdf;

/// <summary>
/// The scan shown in the workspace: page count, content identity and source path, and the render state and raster of
/// the displayed page. It owns the raster; a replaced raster is handed back so callers dispose it after the view
/// shows the new one.
/// </summary>
internal sealed class LivePdfScan : IDisposable
{
    internal int PageCount { get; private set; }

    internal string? Identity { get; private set; }

    internal string? SourcePath { get; set; }

    internal bool Rendering { get; private set; }

    internal string? RenderError { get; private set; }

    internal int RenderedPage { get; private set; }

    internal Bitmap? Raster { get; private set; }

    /// <summary>Each page's size at zoom 1, in the units of its rendered raster.</summary>
    internal IReadOnlyList<Size> PageSizes { get; private set; } = [];

    internal void Bind( int pageCount, string identity, string? sourcePath, IReadOnlyList<Size> pageSizes )
    {
        PageCount = pageCount;
        Identity = identity;
        SourcePath = sourcePath;
        PageSizes = pageSizes;
    }

    internal void BeginRender()
    {
        Rendering = true;
        RenderError = null;
    }

    /// <summary>Records the displayed page and returns the previous raster for disposal once the view no longer shows it.</summary>
    internal Bitmap? Show( int page, Bitmap raster )
    {
        var previous = Raster;
        RenderedPage = page;
        Raster = raster;
        return previous;
    }

    internal void CompleteRender() => Rendering = false;

    internal void FailRender( string message )
    {
        Rendering = false;
        RenderError = message;
    }

    /// <summary>Forgets the scan identity, page count and render state; the raster is released separately after the view detaches it.</summary>
    internal void Clear()
    {
        PageSizes = [];
        Identity = null;
        RenderedPage = 0;
        PageCount = 0;
        Rendering = false;
        RenderError = null;
    }

    internal void ReleaseRaster()
    {
        Raster?.Dispose();
        Raster = null;
    }

    public void Dispose() => ReleaseRaster();
}
