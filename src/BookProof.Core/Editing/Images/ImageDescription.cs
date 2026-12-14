using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Vipl.BookProof.Core;

/// <summary>
/// Reads the description an image file states about itself (#690, transferred from #453 <c>altFromMetadata</c>): the XMP
/// <c>dc:description</c>, the Exif <c>ImageDescription</c> or the PNG <c>Description</c> text, then the XMP or PNG title.
/// Nothing is inferred from the pixels or the file name, so a file that states nothing has no description.
/// </summary>
public static class ImageDescription
{
    /// <summary>The longest stated description used as alternate text; a longer one is a caption or an essay, not a label.</summary>
    public const int MaximumLength = 1000;

    /// <summary>The most segments or chunks read before giving up on a damaged or hostile file.</summary>
    private const int MaximumBlocks = 4096;

    /// <summary>The largest compressed PNG text read; the inflated text is bounded the same way.</summary>
    private const int MaximumTextBytes = 64 * 1024;

    private const string PngDescriptionKeyword = "Description";
    private const string PngTitleKeyword = "Title";
    private const string XmpKeyword = "XML:com.adobe.xmp";
    private const string XmpSignature = "http://ns.adobe.com/xap/1.0/\0";
    private const ushort ExifImageDescriptionTag = 0x010E;

    private static readonly XNamespace Rdf = "http://www.w3.org/1999/02/22-rdf-syntax-ns#";
    private static readonly XNamespace DublinCore = XmlNamespaces.DublinCore;

    // Cameras write their model into ImageDescription when the photographer writes nothing; that names the camera, not the image.
    private static readonly string[] CameraPlaceholders = [ "OLYMPUS DIGITAL CAMERA", "SONY DSC", "DIGITAL CAMERA", "DCIM", "Default" ];

    private static ReadOnlySpan<byte> PngSignature => [ 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A ];

    /// <summary>The description the image states about itself, or null when it states none that can serve as alternate text.</summary>
    public static string? Read( ReadOnlySpan<byte> image )
    {
        var stated = new Stated();
        if ( image.StartsWith( PngSignature ) )
        {
            ReadPng( image, stated );
        }
        else if ( image.Length > 2 && image[ 0 ] == 0xFF && image[ 1 ] == 0xD8 )
        {
            ReadJpeg( image, stated );
        }

        return stated.Best();
    }

    private static void ReadPng( ReadOnlySpan<byte> image, Stated stated )
    {
        var position = PngSignature.Length;
        for ( var block = 0; block < MaximumBlocks && position + 12 <= image.Length; block ++ )
        {
            var length = BinaryPrimitives.ReadUInt32BigEndian( image[ position .. ] );
            if ( length > image.Length - position - 12 )
                return;
            var type = Encoding.ASCII.GetString( image.Slice( position + 4, 4 ) );
            var data = image.Slice( position + 8, ( int ) length );
            switch ( type )
            {
                case "IEND":
                    return;
                case "tEXt" or "zTXt" or "iTXt":
                    ReadPngText( type, data, stated );
                    break;
            }

            position += ( int ) length + 12;
        }
    }

    private static void ReadPngText( string type, ReadOnlySpan<byte> data, Stated stated )
    {
        var separator = data.IndexOf( ( byte ) 0 );
        if ( separator <= 0 )
            return;
        var keyword = Encoding.Latin1.GetString( data[ .. separator ] );
        var rest = data[ ( separator + 1 ) .. ];
        var text = type switch
        {
            "tEXt" => Encoding.Latin1.GetString( rest ),
            "zTXt" => rest.Length > 1 && Inflated( rest[ 1 .. ] ) is { } inflated ? Encoding.Latin1.GetString( inflated ) : null,
            _ => InternationalText( rest )
        };
        if ( text is null )
            return;
        switch ( keyword )
        {
            case XmpKeyword:
                ReadXmp( text, stated );
                break;
            case PngDescriptionKeyword:
                stated.FileDescription ??= text;
                break;
            case PngTitleKeyword:
                stated.FileTitle ??= text;
                break;
        }
    }

    // iTXt: compression flag, method, language tag, translated keyword, then UTF-8 text.
    private static string? InternationalText( ReadOnlySpan<byte> rest )
    {
        if ( rest.Length < 2 )
            return null;
        var compressed = rest[ 0 ] == 1;
        rest = rest[ 2 .. ];
        for ( var skipped = 0; skipped < 2; skipped ++ )
        {
            var end = rest.IndexOf( ( byte ) 0 );
            if ( end < 0 )
                return null;
            rest = rest[ ( end + 1 ) .. ];
        }

        return compressed ? Inflated( rest ) is { } inflated ? Encoding.UTF8.GetString( inflated ) : null : Encoding.UTF8.GetString( rest );
    }

    private static byte[]? Inflated( ReadOnlySpan<byte> compressed )
    {
        if ( compressed.Length > MaximumTextBytes )
            return null;
        try
        {
            using var input = new ZLibStream( new MemoryStream( [ .. compressed ] ), CompressionMode.Decompress );
            var buffer = new byte[ MaximumTextBytes + 1 ];
            var total = 0;
            int read;
            while ( total < buffer.Length && ( read = input.Read( buffer, total, buffer.Length - total ) ) > 0 )
            {
                total += read;
            }

            return total > MaximumTextBytes ? null : buffer[ .. total ];
        }
        catch ( InvalidDataException )
        {
            return null;
        }
    }

    private static void ReadJpeg( ReadOnlySpan<byte> image, Stated stated )
    {
        var position = 2;
        for ( var block = 0; block < MaximumBlocks && position + 4 <= image.Length && image[ position ] == 0xFF; block ++ )
        {
            var marker = image[ position + 1 ];

            // The image data starts at the scan; no metadata segment follows it.
            if ( marker is 0xDA or 0xD9 )
                return;
            var length = BinaryPrimitives.ReadUInt16BigEndian( image[ ( position + 2 ) .. ] );
            if ( length < 2 || position + 2 + length > image.Length )
                return;
            var segment = image.Slice( position + 4, length - 2 );
            if ( marker == 0xE1 )
            {
                ReadApplicationSegment( segment, stated );
            }

            position += 2 + length;
        }
    }

    private static void ReadApplicationSegment( ReadOnlySpan<byte> segment, Stated stated )
    {
        if ( segment.StartsWith( "Exif\0\0"u8 ) )
        {
            stated.ExifDescription ??= ExifImageDescription( segment[ 6 .. ] );
        }
        else if ( segment.StartsWith( Encoding.ASCII.GetBytes( XmpSignature ) ) )
        {
            ReadXmp( Encoding.UTF8.GetString( segment[ XmpSignature.Length .. ] ), stated );
        }
    }

    // The first image file directory of a TIFF header, which holds ImageDescription as ASCII.
    private static string? ExifImageDescription( ReadOnlySpan<byte> tiff )
    {
        if ( tiff.Length < 8 )
            return null;
        var little = tiff[ 0 ] == ( byte ) 'I';
        if ( !little && tiff[ 0 ] != ( byte ) 'M' )
            return null;
        var directory = ( int ) Read32( tiff[ 4 .. ], little );
        if ( directory < 8 || directory + 2 > tiff.Length )
            return null;
        var count = Read16( tiff[ directory .. ], little );
        for ( var index = 0; index < count && directory + 2 + ( index + 1 ) * 12 <= tiff.Length; index ++ )
        {
            var entry = tiff.Slice( directory + 2 + index * 12, 12 );
            if ( Read16( entry, little ) != ExifImageDescriptionTag || Read16( entry[ 2 .. ], little ) != 2 )
                continue;
            var length = Read32( entry[ 4 .. ], little );
            if ( length > MaximumTextBytes )
                return null;
            var value = length <= 4 ? entry.Slice( 8, ( int ) length ) : Within( tiff, Read32( entry[ 8 .. ], little ), length );
            return Encoding.UTF8.GetString( value ).TrimEnd( '\0' );
        }

        return null;
    }

    private static ReadOnlySpan<byte> Within( ReadOnlySpan<byte> tiff, uint offset, uint length ) =>
        offset + ( long ) length <= tiff.Length ? tiff.Slice( ( int ) offset, ( int ) length ) : [];

    private static ushort Read16( ReadOnlySpan<byte> bytes, bool little ) =>
        little ? BinaryPrimitives.ReadUInt16LittleEndian( bytes ) : BinaryPrimitives.ReadUInt16BigEndian( bytes );

    private static uint Read32( ReadOnlySpan<byte> bytes, bool little ) =>
        little ? BinaryPrimitives.ReadUInt32LittleEndian( bytes ) : BinaryPrimitives.ReadUInt32BigEndian( bytes );

    private static void ReadXmp( string xmp, Stated stated )
    {
        XDocument document;
        try
        {
            using var reader = XmlReader.Create( new StringReader( xmp.TrimEnd( '\0' ) ), new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null
            } );
            document = XDocument.Load( reader );
        }
        catch ( XmlException )
        {
            return;
        }

        stated.XmpDescription ??= Alternative( document.Descendants( DublinCore + "description" ).FirstOrDefault() );
        stated.XmpTitle ??= Alternative( document.Descendants( DublinCore + "title" ).FirstOrDefault() );
    }

    // A language alternative: the default entry, else the first one, else the element's own text.
    private static string? Alternative( XElement? property )
    {
        if ( property is null )
            return null;
        var entries = property.Descendants( Rdf + "li" ).ToList();
        var preferred = entries.FirstOrDefault( entry => ( string? ) entry.Attribute( XNamespace.Xml + "lang" ) == "x-default" ) ?? entries.FirstOrDefault();
        return preferred?.Value ?? property.Value;
    }

    /// <summary>What one file states, by source, so the most specific description wins whatever order the blocks come in.</summary>
    private sealed class Stated
    {
        public string? XmpDescription { get; set; }

        public string? ExifDescription { get; set; }

        public string? FileDescription { get; set; }

        public string? XmpTitle { get; set; }

        public string? FileTitle { get; set; }

        public string? Best() => new[]
        {
            XmpDescription, ExifDescription, FileDescription, XmpTitle, FileTitle
        }
            .Select( text => text?.Trim() )
            .FirstOrDefault( Usable );

        private static bool Usable( string? text ) => !string.IsNullOrEmpty( text ) && text.Length <= MaximumLength
            && !CameraPlaceholders.Contains( text, StringComparer.OrdinalIgnoreCase ) && !text.Any( char.IsControl );
    }
}
