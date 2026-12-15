using PDFtoImage;
using SkiaSharp;
using RenderOptions = PDFtoImage.RenderOptions;

namespace Vipl.BookProof.PdfEvidence;

/// <summary>
/// The PDF renderer of every platform: PDFium through PDFtoImage, linked natively on the desktop and mobile platforms and
/// into the WebAssembly module in the browser, so scans are read and rendered inside the browser tab (#572).
/// </summary>
public static class PdfRasterizer
{
    public static int PageCount( Stream pdf ) => Conversion.GetPageCount( pdf );

    /// <summary>Each page's size in PDF points.</summary>
    public static IReadOnlyList<Size> PageSizes( byte[] pdf ) =>
        [ .. Conversion.GetPageSizes( pdf ).Select( size => new Size( size.Width, size.Height ) ) ];

    public static SKBitmap RenderPage( Stream pdf, int pageIndex, int dpi ) =>
        Conversion.ToImage( pdf, page: pageIndex, options: new RenderOptions( Dpi: dpi ) );
}
