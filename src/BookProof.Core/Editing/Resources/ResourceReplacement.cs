namespace Vipl.BookProof.Core;

/// <summary>
/// The rules for replacing a binary image or font at its own path. Its references, manifest entry and media type stay
/// as they are, so the replacement must be a file of the format that the resource's path, or its declared media type
/// when the path has no known extension, already names.
/// </summary>
public static class ResourceReplacement
{
    private static readonly string[] RecognizedExtensions = [ ".png", ".jpg", ".jpeg", ".gif", ".webp", ".ttf", ".otf", ".woff", ".woff2" ];

    /// <summary>The recognized format a replacement for <paramref name="resource"/> must have, or null when it is not replaceable.</summary>
    private static string? RequiredMediaType( BookResource resource )
    {
        if ( resource.IsText || resource.Group is not ( ResourceGroup.Images or ResourceGroup.Fonts ) )
            return null;
        var byExtension = EpubFormat.MediaTypeFor( Path.GetExtension( resource.Path ).ToLowerInvariant() );
        var media = Recognized( byExtension ) ? byExtension : resource.MediaType;
        return Recognized( media ) ? media : null;
    }

    public static bool CanReplace( BookResource resource ) => RequiredMediaType( resource ) is not null;

    /// <summary>File picker patterns for the extensions of the format a replacement must have.</summary>
    public static string[] FilePatterns( BookResource resource )
    {
        var media = RequiredMediaType( resource ) ?? throw new InvalidDataException( NotReplaceable( resource ) );
        return [ .. RecognizedExtensions.Where( extension => EpubFormat.MediaTypeFor( extension ) == media ).Select( extension => "*" + extension ) ];
    }

    /// <summary>Refuses a replacement that is too large, unchanged, unrecognized or of a different format than the resource.</summary>
    internal static void Validate( BookResource resource, ReadOnlySpan<byte> current, ReadOnlySpan<byte> replacement )
    {
        var required = RequiredMediaType( resource ) ?? throw new InvalidDataException( NotReplaceable( resource ) );
        if ( replacement.Length > Book.MaximumResourceBytes )
        {
            throw new InvalidDataException( ErrorText.TheReplacementExceedsTheResourceLimit );
        }

        if ( replacement.SequenceEqual( current ) )
        {
            throw new InvalidDataException( ErrorText.Format( ErrorText.TheReplacementHasTheSameBytesAs, resource.Path ) );
        }

        var media = BinaryFormat.MediaType( replacement ) ?? throw new InvalidDataException( ErrorText.TheReplacementIsNotARecognizedImageOrFont );
        if ( media != required )
        {
            throw new InvalidDataException( ErrorText.Format( ErrorText.TheReplacementFormatDiffersFromTheResource, media, resource.Path, required ) );
        }
    }

    private static bool Recognized( string media ) => RecognizedExtensions.Any( extension => EpubFormat.MediaTypeFor( extension ) == media );

    private static string NotReplaceable( BookResource resource ) => ErrorText.Format( ErrorText.OnlyBinaryImagesAndFontsCanBeReplaced, resource.Path, resource.MediaType );
}
