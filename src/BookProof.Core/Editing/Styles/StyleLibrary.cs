using System.Text.Json;

namespace BookProof.Core;

/// <summary>A portable, versioned set of named style definitions that another book can import.</summary>
public sealed record StyleLibraryDocument( int Version, ImmutableArray<NamedStyle> Styles );

/// <summary>Writes and reads style libraries: JSON with a format version, validated definitions and unique identities.</summary>
public static class StyleLibrary
{
    public const int CurrentVersion = 1;
    public const string FileExtension = ".bpstyles";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static string Serialize( IEnumerable<NamedStyle> styles ) =>
        JsonSerializer.Serialize( new StyleLibraryDocument( CurrentVersion, [ .. Validated( styles ) ] ), JsonOptions );

    /// <summary>Reads a library, refusing another format version, unsupported CSS and repeated identities or classes.</summary>
    public static StyleLibraryDocument Parse( string json )
    {
        StyleLibraryDocument? document;
        try
        {
            document = JsonSerializer.Deserialize<StyleLibraryDocument>( json, JsonOptions );
        }
        catch ( JsonException error )
        {
            throw new InvalidDataException( ErrorText.TheStyleLibraryCannotBeRead, error );
        }

        if ( document is null || document.Styles.IsDefault )
        {
            throw new InvalidDataException( ErrorText.TheStyleLibraryCannotBeRead );
        }

        if ( document.Version != CurrentVersion )
        {
            throw new InvalidDataException( ErrorText.Format( ErrorText.UnsupportedStyleLibraryVersion, document.Version ) );
        }

        return document with
        {
            Styles = [ .. Validated( document.Styles ) ]
        };
    }

    public static async Task WriteAsync( IReadOnlyList<NamedStyle> styles, string destination, IEnumerable<string?> protectedPaths, CancellationToken ct = default )
    {
        var inputs = protectedPaths.ToArray();
        var path = ValidateDestination( destination, inputs );
        var bytes = System.Text.Encoding.UTF8.GetBytes( Serialize( styles ) );
        await OutputFile.WriteAsync( path, stream => stream.WriteAsync( bytes, ct ).AsTask(), () => ValidateDestination( path, inputs ), ct );
    }

    private static string ValidateDestination( string destination, IEnumerable<string?> protectedPaths )
    {
        var path = Path.GetFullPath( destination );
        if ( !Path.GetExtension( path ).Equals( FileExtension, StringComparison.OrdinalIgnoreCase ) )
        {
            throw new InvalidDataException( ErrorText.ChooseStyleLibraryDestination );
        }

        OutputFile.ProtectInputs( path, protectedPaths, ErrorText.TheStyleLibraryMustUseADifferentPath );
        return path;
    }

    private static NamedStyle[] Validated( IEnumerable<NamedStyle> styles )
    {
        var validated = styles.Select( BookStyles.Validate ).ToArray();
        if ( validated.Length == 0 || validated.DistinctBy( style => style.Id ).Count() != validated.Length || validated.DistinctBy( style => style.ClassName ).Count() != validated.Length )
        {
            throw new InvalidDataException( ErrorText.TheStyleLibraryCannotBeRead );
        }

        return validated;
    }
}
