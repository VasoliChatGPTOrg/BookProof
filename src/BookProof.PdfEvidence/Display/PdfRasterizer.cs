using System.Runtime.InteropServices;
using PDFtoImage;
using PDFtoImage.Exceptions;
using SkiaSharp;
using RenderOptions = PDFtoImage.RenderOptions;

namespace Vipl.BookProof.PdfEvidence;

/// <summary>
/// The PDF renderer of every platform: PDFium through PDFtoImage, linked natively on the desktop and mobile platforms and
/// into the WebAssembly module in the browser, so scans are read and rendered inside the browser tab (#572).
/// </summary>
public static class PdfRasterizer
{
    private const int LosslessPngQuality = 100;

    public static int PageCount( Stream pdf ) => Conversion.GetPageCount( pdf );

    /// <summary>Each page's size in PDF points.</summary>
    public static IReadOnlyList<Size> PageSizes( byte[] pdf ) =>
        [ .. Conversion.GetPageSizes( pdf ).Select( size => new Size( size.Width, size.Height ) ) ];

    /// <summary>One page, counted from zero, as a PNG image. PDFium reads the PDF's own bytes in place and never writes to them.</summary>
    public static byte[] RenderPagePng( ImmutableArray<byte> pdf, int pageIndex, int dpi )
    {
        using var stream = new MemoryStream( ImmutableCollectionsMarshal.AsArray( pdf ) ?? [], writable: false );
        using var bitmap = Conversion.ToImage( stream, page: pageIndex, options: new RenderOptions( Dpi: dpi ) );
        using var encoded = bitmap.Encode( SKEncodedImageFormat.Png, quality: LosslessPngQuality );
        return encoded.ToArray();
    }

    /// <summary>
    /// One page, counted from zero, as the PNG image an OCR engine reads (#686), or null when the PDF has no such page or PDFium cannot
    /// render it, so the caller reports the page as unread instead of failing the whole scan.
    /// </summary>
    public static ImmutableArray<byte>? PageImage( ImmutableArray<byte> pdf, int pageIndex, int dpi )
    {
        try
        {
            return ImmutableCollectionsMarshal.AsImmutableArray( RenderPagePng( pdf, pageIndex, dpi ) );
        }
        catch ( Exception error ) when ( error is PdfException or ArgumentOutOfRangeException )
        {
            return null;
        }
    }
}
