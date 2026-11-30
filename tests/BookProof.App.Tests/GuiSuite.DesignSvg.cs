using System.Text;
using Avalonia.Automation;
using Avalonia.Media.Imaging;
using SkiaSharp;

internal sealed partial class GuiSuite
{
    private void DesignSvg() => Test( "Design paints external SVG, an inline gradient and an EPUB SVG raster wrapper",
        () =>
    {
        const string vectors = "graphics/colored shapes.svg";
        const string cover = "graphics/cover.svg";
        const string ns = XmlNamespaces.Svg;
        const string red = "<svg xmlns='" + ns + "' viewBox='0 0 80 40'><rect width='80' height='40' fill='#ff0000'/></svg>";
        const string wrapper = "<svg xmlns='" + ns + "' xmlns:xlink='http://www.w3.org/1999/xlink' width='40' height='20' viewBox='0 0 40 20'><image xlink:href='raster/picture.png' width='40' height='20'/></svg>";
        const string inline = "<svg xmlns='" + ns + "' viewBox='0 0 40 20'><title>Inline gradient</title><defs><linearGradient id='paint'><stop stop-color='#00ff00'/><stop offset='1' stop-color='#00bb00'/></linearGradient></defs><g transform='translate(1,1)'><rect width='38' height='18' fill='url(#paint)'/></g></svg>";
        const string invalid = "<!DOCTYPE svg [<!ENTITY invalid SYSTEM 'file:///etc/hosts'>]><svg xmlns='" + ns + "'>&invalid;</svg>";
        var book = NavigationBook();
        book.Resources[ vectors ] = [ .. Encoding.UTF8.GetBytes( red ) ];
        book.Resources[ cover ] = [ .. Encoding.UTF8.GetBytes( wrapper ) ];
        book.Resources[ "graphics/invalid.svg" ] = [ .. Encoding.UTF8.GetBytes( invalid ) ];
        using ( var pixels = new SKBitmap( 4, 2 ) )
        {
            pixels.Erase( SKColors.Blue );
            using var raster = SKImage.FromBitmap( pixels );
            using var png = raster.Encode( SKEncodedImageFormat.Png, 100 );
            book.Resources[ "graphics/raster/picture.png" ] = [ .. png.ToArray() ];
        }

        const string chapter = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>SVG</title></head><body><img src='graphics/colored%20shapes.svg' alt='External SVG' style='max-width:60px'/><img src='graphics/cover.svg' alt='Cover SVG'/>";
        var source = chapter + inline + "<img src='graphics/invalid.svg' alt='Invalid SVG'/></body></html>";
        Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", source ) );
        var snapshot = Snapshot( book );
        var studio = OpenRevision( book );
        Execute( studio, "current-html", "view-split", "continuous" );
        var flow = studio.Views[ BookSide.Revision ].DesignFlow!;
        WaitForUi( () => flow.GetVisualDescendants().OfType<Image>().Count( image => image.Source is Bitmap ) == 3 );
        var external = FindSvgImage( "External SVG" );
        Check( external.PixelSize.Width == 80 && external.PixelSize.Height == 40 && Pixel( external ).Red > 240 );
        Check( Pixel( FindSvgImage( "Inline gradient" ) ).Green > 150 );
        Check( Pixel( FindSvgImage( "Cover SVG" ) ).Blue > 240 );
        WaitForUi( () => flow.GetVisualDescendants().OfType<TextBlock>().Any( label => label.Text == UiText.Format( UiText.DesignImageOpenInCode, "Invalid SVG" ) ) );
        Check( Preserved( book, snapshot ) && studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source );
        studio.CloseTestSession();

        Bitmap FindSvgImage( string title ) => ( Bitmap ) flow.GetVisualDescendants().OfType<Image>()
            .Single( item => AutomationProperties.GetName( item ) == title ).Source!;

        static SKColor Pixel( Bitmap bitmap )
        {
            using var png = new MemoryStream();
            bitmap.Save( png, PngBitmapEncoderOptions.Default );
            png.Position = 0;
            using var decoded = SKBitmap.Decode( png );
            return decoded.GetPixel( decoded.Width / 2, decoded.Height / 2 );
        }
    } );
}
