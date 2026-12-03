using SkiaSharp;

namespace Vipl.BookProof.App.Pdf;

/// <summary>
/// The browser has no synchronous PDF renderer yet, so scans are refused with the localized reason and the rest of the
/// editor keeps working. The seam has the same members as the native renderer.
/// </summary>
internal static class PdfRasterizer
{
    internal static bool IsSupported => false;

    internal static int PageCount( Stream pdf ) => throw Unavailable();

    internal static IReadOnlyList<Size> PageSizes( byte[] pdf ) => throw Unavailable();

    internal static SKBitmap RenderPage( Stream pdf, int pageIndex, int dpi ) => throw Unavailable();

    private static PlatformNotSupportedException Unavailable() => new( UiText.PdfScansUnavailableInBrowser );
}
