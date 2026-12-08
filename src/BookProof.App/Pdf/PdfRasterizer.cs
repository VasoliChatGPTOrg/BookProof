using SkiaSharp;

namespace Vipl.BookProof.App.Pdf;

/// <summary>
/// The PDF renderer of every platform: PDFium through PDFtoImage, linked natively on the desktop and mobile platforms and
/// into the WebAssembly module in the browser, so scans are read and rendered inside the browser tab (#572).
/// </summary>
internal static class PdfRasterizer
{
    internal static int PageCount( Stream pdf ) => PDFtoImage.Conversion.GetPageCount( pdf );

    /// <summary>Each page's size in PDF points.</summary>
    internal static IReadOnlyList<Size> PageSizes( byte[] pdf ) =>
        [ .. PDFtoImage.Conversion.GetPageSizes( pdf ).Select( size => new Size( size.Width, size.Height ) ) ];

    internal static SKBitmap RenderPage( Stream pdf, int pageIndex, int dpi ) =>
        PDFtoImage.Conversion.ToImage( pdf, page: pageIndex, options: new PDFtoImage.RenderOptions( Dpi: dpi ) );
}
