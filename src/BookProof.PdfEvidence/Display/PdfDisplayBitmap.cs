using Avalonia.Media.Imaging;
using SkiaSharp;

namespace Vipl.BookProof.PdfEvidence;

/// <summary>Transform a display copy only. The renderer cache and original PDF bytes are never modified.</summary>
public static class PdfDisplayBitmap
{
    public static Bitmap Create( byte[] png, bool night )
    {
        if ( !night )
        {
            using var stream = new MemoryStream( png, false );
            return new Bitmap( stream );
        }
        using var original = SKImage.FromEncodedData( png ) ?? throw new InvalidDataException( PdfEvidenceText.ThePDFPageImageCannotBeDecoded );
        using var surface = SKSurface.Create( new SKImageInfo( original.Width, original.Height, SKColorType.Bgra8888, SKAlphaType.Premul ) ) ?? throw new InvalidDataException( PdfEvidenceText.ThePDFDisplayImageCannotBeAllocated );
        // Map white paper to #1b242b and black ink to #d9e3ea, preserving antialiased contrast.
        using var filter = SKColorFilter.CreateColorMatrix( [
            - 190f / 255,
            0,
            0,
            0,
            217f / 255,
            0,
            - 191f / 255,
            0,
            0,
            227f / 255,
            0,
            0,
            - 191f / 255,
            0,
            234f / 255,
            0,
            0,
            0,
            1,
            0 ] );
        // The paint is owned by the using declaration before any property is set, so a failing setter cannot leak it.
        using var paint = new SKPaint();
        paint.ColorFilter = filter;
        surface.Canvas.Clear( new SKColor( 27, 36, 43 ) );
        surface.Canvas.DrawImage( original, 0, 0, SKSamplingOptions.Default, paint );
        using var image = surface.Snapshot();
        using var encoded = image.Encode( SKEncodedImageFormat.Png, 100 );
        using var output = encoded.AsStream();
        return new Bitmap( output );
    }
}
