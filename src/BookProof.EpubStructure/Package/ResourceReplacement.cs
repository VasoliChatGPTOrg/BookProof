namespace Vipl.BookProof.EpubStructure;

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

    extension( EditingSession session )
    {
        /// <summary>
        /// Replace the binary contents in place, preserving the manifest and all links in one undoable change. A font that the book ships
        /// obfuscated is given and compared as a program loads it, and is obfuscated again (#705).
        /// </summary>
        public Task ReplaceResourceAsync( string path, ImmutableArray<byte> bytes, CancellationToken ct = default )
            => session.EditRevisionAsync( book =>
            {
                var current = ObfuscatedFonts.Of( book.Resources, book.Metadata ).Readable( path, book.Resources[ path ] );
                Validate( book.GetResource( path ), current.AsSpan(), bytes.AsSpan() );
                ObfuscatedFontEdits.Replace( book, path, bytes );
            },
                ErrorText.Format( EpubStructureErrors.TheRevisionChangedBeforeWasReplaced, path ),
                ct );
    }

    /// <summary>Refuses a replacement that is too large, unchanged, unrecognized or of a different format than the resource.</summary>
    private static void Validate( BookResource resource, ReadOnlySpan<byte> current, ReadOnlySpan<byte> replacement )
    {
        var required = RequiredMediaType( resource ) ?? throw new InvalidDataException( NotReplaceable( resource ) );
        if ( replacement.Length > Book.MaximumResourceBytes )
        {
            throw new InvalidDataException( EpubStructureErrors.TheReplacementExceedsTheResourceLimit );
        }

        if ( replacement.SequenceEqual( current ) )
        {
            throw new InvalidDataException( ErrorText.Format( EpubStructureErrors.TheReplacementHasTheSameBytesAs, resource.Path ) );
        }

        var media = BinaryFormat.MediaType( replacement ) ?? throw new InvalidDataException( EpubStructureErrors.TheReplacementIsNotARecognizedImageOrFont );
        if ( media != required )
        {
            throw new InvalidDataException( ErrorText.Format( EpubStructureErrors.TheReplacementFormatDiffersFromTheResource, media, resource.Path, required ) );
        }
    }

    private static bool Recognized( string media ) => RecognizedExtensions.Any( extension => EpubFormat.MediaTypeFor( extension ) == media );

    private static string NotReplaceable( BookResource resource ) => ErrorText.Format( EpubStructureErrors.OnlyBinaryImagesAndFontsCanBeReplaced, resource.Path, resource.MediaType );
}
