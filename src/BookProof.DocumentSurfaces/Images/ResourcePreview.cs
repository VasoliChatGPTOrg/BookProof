using Avalonia.Media.Imaging;
using SkiaSharp;

namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>A display copy of a committed image, or a sample drawn with a committed font, which the book may ship obfuscated (#706); the resource bytes are only read.</summary>
public sealed class ResourcePreview : IDisposable
{
    // A font sample is drawn in black ink on white paper, so every theme shows the same glyphs at the same size.
    private const float FontSampleSize = 28;
    private const float FontSampleInset = 12;

    private ResourcePreview( Bitmap? image, string description )
    {
        Image = image;
        Description = description;
    }

    public Bitmap? Image { get; }

    public string Description { get; }

    public static ResourcePreview Create( BookResource resource, ImmutableArray<byte> bytes, ObfuscatedFonts fonts ) => resource switch
    {
        { IsText: true } => new( null, DocumentSurfacesText.NoPreviewForThisResource ),
        { Group: ResourceGroup.Images } => ImagePreview( bytes ),
        { Group: ResourceGroup.Fonts } => FontPreview( fonts.Readable( resource.Path, bytes ) ),
        _ => new( null, DocumentSurfacesText.NoPreviewForThisResource )
    };

    private static ResourcePreview ImagePreview( ImmutableArray<byte> bytes )
    {
        // The preview owns the image once it exists; until then a failure releases it.
        var image = DisplayImage.Decode( bytes );
        try
        {
            if ( image is null )
                return new( null, DocumentSurfacesText.TheseBytesAreNotAReadableImage );
            var preview = new ResourcePreview( image, ControlsText.Format( DocumentSurfacesText.ImagePixelSize, image.PixelSize.Width, image.PixelSize.Height ) );
            image = null;
            return preview;
        }
        finally
        {
            image?.Dispose();
        }
    }

    private static ResourcePreview FontPreview( ImmutableArray<byte> bytes )
    {
        using var data = SKData.CreateCopy( bytes.AsSpan() );
        using var typeface = SKTypeface.FromData( data );
        if ( typeface is null )
            return new( null, DocumentSurfacesText.TheseBytesAreNotAReadableFont );
        using var font = new SKFont( typeface, FontSampleSize );
        var sample = DocumentSurfacesText.FontPreviewSample;
        var width = ( int ) MathF.Ceiling( font.MeasureText( sample ) + 2 * FontSampleInset );
        var height = ( int ) MathF.Ceiling( font.Spacing + 2 * FontSampleInset );
        using var surface = SKSurface.Create( new SKImageInfo( width, height, SKColorType.Bgra8888, SKAlphaType.Premul ) );
        if ( surface is null )
            return new( null, DocumentSurfacesText.TheseBytesAreNotAReadableFont );
        using var ink = new SKPaint();
        ink.Color = SKColors.Black;
        ink.IsAntialias = true;
        surface.Canvas.Clear( SKColors.White );
        surface.Canvas.DrawText( sample, FontSampleInset, FontSampleInset - font.Metrics.Ascent, SKTextAlign.Left, font, ink );
        using var image = surface.Snapshot();
        using var encoded = image.Encode( SKEncodedImageFormat.Png, 100 );
        using var output = encoded.AsStream();
        var style = typeface.FontStyle;
        return new ResourcePreview( new Bitmap( output ), ControlsText.Format( DocumentSurfacesText.FontPreviewDetails, typeface.FamilyName, style.Weight, style.Width, SlantLabel( style.Slant ), typeface.GlyphCount ) );
    }

    private static string SlantLabel( SKFontStyleSlant slant ) => slant switch
    {
        SKFontStyleSlant.Italic => ControlsText.FontSlantItalic,
        SKFontStyleSlant.Oblique => DocumentSurfacesText.FontSlantOblique,
        _ => DocumentSurfacesText.FontSlantUpright
    };

    public void Dispose() => Image?.Dispose();
}
