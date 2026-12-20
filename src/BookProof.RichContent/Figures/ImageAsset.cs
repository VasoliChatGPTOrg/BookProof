namespace Vipl.BookProof.RichContent;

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
            throw new InvalidDataException( RichContentText.ImageExceedsResourceLimit );
        }
        var extension = BinaryFormat.ImageExtension( bytes ) ?? throw new InvalidDataException( RichContentText.ImageFormatNotSupported );
        var basename = Path.GetFileNameWithoutExtension( name.Replace( '\\', '/' ) );
        basename = string.Concat( basename.Where( character => char.IsLetterOrDigit( character ) || character is '-' or '_' ) );
        return new( ( basename.Length == 0 ? "image" : basename ) + extension, EpubFormat.MediaTypeFor( extension ), [ .. bytes ] );
    }
}
