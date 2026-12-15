using System.Text.Json;
using System.Text.Json.Serialization;

namespace Vipl.BookProof.Formatting;

/// <summary>A portable, versioned set of named style definitions that another book can import.</summary>
public sealed record StyleLibraryDocument( int Version, ImmutableArray<NamedStyle> Styles );

/// <summary>Writes and reads style libraries: JSON with a format version, validated definitions and unique identities.</summary>
public static partial class StyleLibrary
{
    public const int CurrentVersion = 1;
    public const string FileExtension = ".bpstyles";

    public static string Serialize( IEnumerable<NamedStyle> styles ) =>
        JsonSerializer.Serialize( new StyleLibraryDocument( CurrentVersion, [ .. Validated( styles ) ] ), LibraryJson.Default.StyleLibraryDocument );

    /// <summary>Reads a library, refusing another format version, unsupported CSS and repeated identities or classes.</summary>
    public static StyleLibraryDocument Parse( string json )
    {
        StyleLibraryDocument? document;
        try
        {
            document = JsonSerializer.Deserialize( json, LibraryJson.Default.StyleLibraryDocument );
        }
        catch ( JsonException error )
        {
            throw new InvalidDataException( FormattingText.TheStyleLibraryCannotBeRead, error );
        }

        if ( document is null || document.Styles.IsDefault )
        {
            throw new InvalidDataException( FormattingText.TheStyleLibraryCannotBeRead );
        }

        if ( document.Version != CurrentVersion )
        {
            throw new InvalidDataException( ErrorText.Format( FormattingText.UnsupportedStyleLibraryVersion, document.Version ) );
        }

        return document with
        {
            Styles = [ .. Validated( document.Styles ) ]
        };
    }

    public static Task WriteAsync( IReadOnlyList<NamedStyle> styles, string destination, IEnumerable<string?> protectedPaths, CancellationToken ct = default )
        => OutputFile.WriteTextAsync( destination, FileExtension, Serialize( styles ), protectedPaths,
            FormattingText.ChooseStyleLibraryDestination, FormattingText.TheStyleLibraryMustUseADifferentPath, ct );

    private static NamedStyle[] Validated( IEnumerable<NamedStyle> styles )
    {
        var validated = styles.Select( BookStyles.Validate ).ToArray();
        if ( validated.Length == 0 || validated.DistinctBy( style => style.Id ).Count() != validated.Length || validated.DistinctBy( style => style.ClassName ).Count() != validated.Length )
        {
            throw new InvalidDataException( FormattingText.TheStyleLibraryCannotBeRead );
        }

        return validated;
    }

    [ JsonSourceGenerationOptions( WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase ) ]
    [ JsonSerializable( typeof( StyleLibraryDocument ) ) ]
    private sealed partial class LibraryJson : JsonSerializerContext;
}
