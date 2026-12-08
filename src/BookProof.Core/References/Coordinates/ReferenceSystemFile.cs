using System.Text.Json;
using System.Text.Json.Serialization;

namespace Vipl.BookProof.Core;

/// <summary>
/// The project archive entry that holds the reference systems (docs/design/reference-coordinates.md). It is written only for a library
/// that defines something, with a source-generated serializer, so the same library always writes the same bytes. Reading is strict:
/// an unsupported version, a malformed or duplicate member and an invalid library fail loading the project with a localized error.
/// </summary>
internal static partial class ReferenceSystemFile
{
    internal const string ArchiveEntry = "references.json";
    private const string VersionMember = "schemaVersion";

    internal static byte[] Write( ReferenceSystemLibrary library ) => JsonSerializer.SerializeToUtf8Bytes( library, ReferenceSystemJson.Default.ReferenceSystemLibrary );

    internal static ReferenceSystemLibrary Read( byte[] json )
    {
        var version = ReadVersion( json );
        if ( version != ReferenceSystemLibrary.CurrentVersion )
        {
            throw new InvalidDataException( ErrorText.Format( ErrorText.UnsupportedReferenceSystemsVersion, version, ReferenceSystemLibrary.CurrentVersion ) );
        }

        ReferenceSystemLibrary library;
        try
        {
            library = JsonSerializer.Deserialize( json, ReferenceSystemJson.Default.ReferenceSystemLibrary ) ?? throw new InvalidDataException( ErrorText.InvalidReferenceSystems );
        }
        catch ( JsonException error )
        {
            throw new InvalidDataException( ErrorText.Format( ErrorText.MalformedReferenceSystems, error.Path ?? "$" ), error );
        }

        library.Validate();
        return library;
    }

    /// <summary>The format version, read before the members so a newer format is reported as newer rather than as malformed.</summary>
    private static int ReadVersion( byte[] json )
    {
        try
        {
            using var document = JsonDocument.Parse( json, new JsonDocumentOptions
            {
                AllowDuplicateProperties = false
            } );
            if ( document.RootElement is { ValueKind: JsonValueKind.Object } root && root.TryGetProperty( VersionMember, out var member ) &&
                member.ValueKind == JsonValueKind.Number && member.TryGetInt32( out var version ) )
                return version;
        }
        catch ( JsonException error )
        {
            throw new InvalidDataException( ErrorText.Format( ErrorText.MalformedReferenceSystems, error.Path ?? "$" ), error );
        }

        throw new InvalidDataException( ErrorText.InvalidReferenceSystems );
    }

    [ JsonSourceGenerationOptions( WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true, AllowDuplicateProperties = false ) ]
    [ JsonSerializable( typeof( ReferenceSystemLibrary ) ) ]
    private sealed partial class ReferenceSystemJson : JsonSerializerContext;
}
