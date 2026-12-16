using Vipl.BookProof.Print;

namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task ImageDescriptionChecks()
    {
        // Issue #690 (transferred #453 acceptance: "fake margins/image removal/alt proposals explicit and previewable ...
        // no fabricated alt text"; setting altFromMetadata "Populate missing alt from image metadata"): the description is
        // read only from what the file states (XMP dc:description, Exif ImageDescription, PNG Description, then a title),
        // camera placeholders and damaged blocks yield nothing, and nothing is guessed from a file without metadata.
        await Test( "An image file's stated description is read from its PNG text, XMP or Exif metadata and nothing is fabricated without it",
            () =>
            {
                const string xmp = "<x:xmpmeta xmlns:x='adobe:ns:meta/'><rdf:RDF xmlns:rdf='http://www.w3.org/1999/02/22-rdf-syntax-ns#'><rdf:Description xmlns:dc='http://purl.org/dc/elements/1.1/'>"
                    + "<dc:title><rdf:Alt><rdf:li xml:lang='x-default'>Naslov</rdf:li></rdf:Alt></dc:title>"
                    + "<dc:description><rdf:Alt><rdf:li xml:lang='en'>A lighthouse</rdf:li><rdf:li xml:lang='x-default'>Svetionik u magli</rdf:li></rdf:Alt></dc:description>"
                    + "</rdf:Description></rdf:RDF></x:xmpmeta>";
                Check( ImageDescription.Read( Png( ( "tEXt", Text( "Title", "Naslov" ) ), ( "tEXt", Text( "Description", " Most na Drini " ) ) ) ) == "Most na Drini"
                    && ImageDescription.Read( Png( ( "iTXt", [ .. Text( "XML:com.adobe.xmp", "" ), 0, 0, 0, 0, .. Encoding.UTF8.GetBytes( xmp ) ] ) ) ) == "Svetionik u magli"
                    && ImageDescription.Read( Png( ( "tEXt", Text( "Title", "Naslov" ) ) ) ) == "Naslov",
                    "A PNG's stated description or title was not read" );
                Check( ImageDescription.Read( Jpeg( "Čamac na reci" ) ) == "Čamac na reci" && ImageDescription.Read( Jpeg( "OLYMPUS DIGITAL CAMERA" ) ) is null
                    && ImageDescription.Read( Png() ) is null && ImageDescription.Read( Jpeg( null ) ) is null
                    && ImageDescription.Read( Png( ( "tEXt", Text( "Description", new string( 'x', ImageDescription.MaximumLength + 1 ) ) ) ) ) is null
                    && ImageDescription.Read( Png( ( "tEXt", Text( "Description", "Opis" ) ) )[ .. 20 ] ) is null && ImageDescription.Read( "GIF89a"u8 ) is null,
                    "An Exif description was not read, or a placeholder, an overlong text, a damaged file or a file without metadata gave a description" );
                return Task.CompletedTask;
            } );
        return;

        static byte[] Text( string keyword, string text ) => [ .. Encoding.Latin1.GetBytes( keyword ), 0, .. Encoding.UTF8.GetBytes( text ) ];
    }

    /// <summary>A JPEG start, an Exif segment whose big-endian directory states the description, when there is one, and the scan.</summary>
    private static byte[] Jpeg( string? description )
    {
        var text = description is null ? [] : Encoding.UTF8.GetBytes( description + "\0" );
        List<byte> tiff = [ ( byte ) 'M', ( byte ) 'M', 0, 42, 0, 0, 0, 8, 0, ( byte ) ( description is null ? 0 : 1 ) ];
        if ( description is not null )
        {
            tiff.AddRange( [ 0x01, 0x0E, 0, 2, 0, 0, 0, ( byte ) text.Length, 0, 0, 0, 26 ] );
            tiff.AddRange( [ 0, 0, 0, 0, .. text ] );
        }

        byte[] segment = [ .. "Exif\0\0"u8, .. tiff ];
        return [ 0xFF,
            0xD8,
            0xFF,
            0xE1,
            ( byte )( ( segment.Length + 2 ) >> 8 ),
            ( byte )( segment.Length + 2 ),
            .. segment,
            0xFF,
            0xDA,
            0,
            2,
            0xFF,
            0xD9 ];
    }
}
