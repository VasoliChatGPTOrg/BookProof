using SkiaSharp;

namespace Vipl.BookProof.App.Pdf;

/// <summary>The native PDF renderer of desktop and mobile platforms; the browser build supplies its own member set.</summary>
internal static class PdfRasterizer
{
    /// <summary>Whether this platform can read and render PDF scans.</summary>
    internal static bool IsSupported => true;

    internal static int PageCount( Stream pdf ) => PDFtoImage.Conversion.GetPageCount( pdf );

    /// <summary>Each page's size in PDF points.</summary>
    internal static IReadOnlyList<Size> PageSizes( byte[] pdf ) =>
        [ .. PDFtoImage.Conversion.GetPageSizes( pdf ).Select( size => new Size( size.Width, size.Height ) ) ];

    internal static SKBitmap RenderPage( Stream pdf, int pageIndex, int dpi ) =>
        PDFtoImage.Conversion.ToImage( pdf, page: pageIndex, options: new PDFtoImage.RenderOptions( Dpi: dpi ) );
}
