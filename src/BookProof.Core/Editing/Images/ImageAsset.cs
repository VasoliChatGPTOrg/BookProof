namespace BookProof.Core;

/// <summary>A recognized raster file with immutable bytes and a portable archive basename.</summary>
public sealed record ImageAsset
{
    public static ImmutableArray<string> FilePatterns { get; } = [ "*.png", "*.jpg", "*.jpeg", "*.gif", "*.webp" ];

    public string Name { get; }
    public string MediaType { get; }
    public ImmutableArray<byte> Bytes { get; }

    private ImageAsset( string name, string mediaType, ImmutableArray<byte> bytes ) => ( Name, MediaType, Bytes ) = ( name, mediaType, bytes );

    public static ImageAsset Create( string name, ReadOnlySpan<byte> bytes )
    {
        if ( bytes.Length > Book.MaximumResourceBytes )
        {
            throw new InvalidDataException( ErrorText.ImageExceedsResourceLimit );
        }
        var extension = Extension( bytes );
        var basename = Path.GetFileNameWithoutExtension( name.Replace( '\\', '/' ) );
        basename = string.Concat( basename.Where( character => char.IsLetterOrDigit( character ) || character is '-' or '_' ) );
        return new( ( basename.Length == 0 ? "image" : basename ) + extension, EpubFormat.MediaTypeFor( extension ), [ .. bytes ] );
    }

    private static string Extension( ReadOnlySpan<byte> bytes )
    {
        if ( bytes.StartsWith( new byte[]
        {
            137, 80, 78, 71, 13, 10, 26, 10
        } ) )
            return ".png";
        if ( bytes.StartsWith( new byte[] { 255, 216, 255 } ) )
            return ".jpg";
        if ( bytes.StartsWith( "GIF87a"u8 ) || bytes.StartsWith( "GIF89a"u8 ) )
            return ".gif";
        if ( bytes.Length >= 12 && bytes.StartsWith( "RIFF"u8 ) && bytes[ 8 .. 12 ].SequenceEqual( "WEBP"u8 ) )
            return ".webp";
        throw new InvalidDataException( ErrorText.ImageFormatNotSupported );
    }
}
