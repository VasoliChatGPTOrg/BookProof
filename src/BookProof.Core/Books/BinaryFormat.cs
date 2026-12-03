namespace Vipl.BookProof.Core;

/// <summary>The binary image and font formats a book can hold, recognized by their leading bytes and never by a file name.</summary>
public static class BinaryFormat
{
    private static ReadOnlySpan<byte> PngSignature => [ 137, 80, 78, 71, 13, 10, 26, 10 ];

    private static ReadOnlySpan<byte> JpegSignature => [ 255, 216, 255 ];

    private static ReadOnlySpan<byte> TrueTypeSignature => [ 0, 1, 0, 0 ];

    /// <summary>The lowercase extension of the recognized image or font format, or null when no format matches.</summary>
    public static string? Extension( ReadOnlySpan<byte> bytes ) => ImageExtension( bytes ) ?? FontExtension( bytes );

    /// <summary>The lowercase extension of a PNG, JPEG, GIF or WebP image, or null.</summary>
    public static string? ImageExtension( ReadOnlySpan<byte> bytes )
    {
        if ( bytes.StartsWith( PngSignature ) )
            return ".png";
        if ( bytes.StartsWith( JpegSignature ) )
            return ".jpg";
        if ( bytes.StartsWith( "GIF87a"u8 ) || bytes.StartsWith( "GIF89a"u8 ) )
            return ".gif";
        if ( bytes.Length >= 12 && bytes.StartsWith( "RIFF"u8 ) && bytes[ 8 .. 12 ].SequenceEqual( "WEBP"u8 ) )
            return ".webp";
        return null;
    }

    /// <summary>The lowercase extension of a TrueType, OpenType, WOFF or WOFF2 font, or null.</summary>
    public static string? FontExtension( ReadOnlySpan<byte> bytes )
    {
        if ( bytes.StartsWith( TrueTypeSignature ) || bytes.StartsWith( "true"u8 ) )
            return ".ttf";
        if ( bytes.StartsWith( "OTTO"u8 ) )
            return ".otf";
        if ( bytes.StartsWith( "wOFF"u8 ) )
            return ".woff";
        if ( bytes.StartsWith( "wOF2"u8 ) )
            return ".woff2";
        return null;
    }

    /// <summary>The media type of a recognized format, or null when <paramref name="bytes"/> match none.</summary>
    public static string? MediaType( ReadOnlySpan<byte> bytes ) => Extension( bytes ) is { } extension ? EpubFormat.MediaTypeFor( extension ) : null;
}
