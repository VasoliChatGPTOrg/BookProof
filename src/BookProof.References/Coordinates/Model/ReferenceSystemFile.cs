using System.Text.Json;
using System.Text.Json.Serialization;
using Vipl.BookProof.References.Localization;

namespace Vipl.BookProof.References;

/// <summary>
/// The project archive entry that holds the reference systems (docs/design/reference-coordinates.md). It is written only for a library
/// that defines something, with a source-generated serializer, so the same library always writes the same bytes. Reading is strict:
/// an unsupported version, a malformed or duplicate member and an invalid library fail loading the project with a localized error.
/// Version 1 (#606), version 2 (#607) and version 3 (#609) entries are migrated to the current version (#686) when they are read and
/// written as the current version.
/// </summary>
internal static partial class ReferenceSystemFile
{
    internal const string ArchiveEntry = "references.json";
    private const string VersionMember = "schemaVersion";
    private const string CoordinatesMember = "coordinates";
    private const string SideMember = "side";
    private const string CorrespondencesMember = "correspondences";
    private const string SourcesMember = "sources";
    private const string IdentifierMember = "identifier";
    private const string RelationMember = "relation";

    internal static byte[] Write( ReferenceSystemLibrary library ) => JsonSerializer.SerializeToUtf8Bytes( library, ReferenceSystemJson.Default.ReferenceSystemLibrary );

    internal static ReferenceSystemLibrary Read( byte[] json )
    {
        var ( version, introducedIn ) = ReadVersion( json );
        if ( version is not ( ReferenceSystemLibrary.FirstVersion or ReferenceSystemLibrary.ProvenanceVersion or ReferenceSystemLibrary.CorrespondenceVersion
            or ReferenceSystemLibrary.CurrentVersion ) )
        {
            throw new InvalidDataException( ErrorText.Format( ReferencesErrors.UnsupportedReferenceSystemsVersion, version, ReferenceSystemLibrary.CurrentVersion ) );
        }

        ReferenceSystemLibrary library;
        try
        {
            library = JsonSerializer.Deserialize( json, ReferenceSystemJson.Default.ReferenceSystemLibrary ) ?? throw new InvalidDataException( ReferencesErrors.InvalidReferenceSystems );
        }
        catch ( JsonException error )
        {
            throw new InvalidDataException( ErrorText.Format( ReferencesErrors.MalformedReferenceSystems, error.Path ?? "$" ), error );
        }

        library = Migrate( library, introducedIn > version );
        library.Validate();
        return library;
    }

    /// <summary>
    /// A version 1 library (#606) has the members of version 2 without provenance, a version 2 library (#607) those of version 3
    /// without sides and correspondences, and a version 3 library (#609) those of version 4 without source identifiers: each is read as
    /// the current version with every coordinate on the revision where it states no side, which was the only text an anchor could name,
    /// no correspondence where it states none and no source identifier. A member of a later version in an earlier entry is malformed
    /// rather than adopted.
    /// </summary>
    private static ReferenceSystemLibrary Migrate( ReferenceSystemLibrary library, bool laterMembers )
    {
        if ( library.SchemaVersion == ReferenceSystemLibrary.CurrentVersion )
            return library;
        if ( laterMembers || library is { SchemaVersion: ReferenceSystemLibrary.FirstVersion, Coordinates.IsDefault: false } &&
            library.Coordinates.Any( coordinate => coordinate is { Provenance: not null } ) )
        {
            throw new InvalidDataException( ReferencesErrors.InvalidReferenceSystems );
        }

        return library with
        {
            SchemaVersion = ReferenceSystemLibrary.CurrentVersion
        };
    }

    /// <summary>
    /// The format version, read before the members so a newer format is reported as newer rather than as malformed, and the latest
    /// version that introduced a member the entry writes: a source identifier or a correspondence's relation (4), or a coordinate's side or
    /// the correspondences (3).
    /// </summary>
    private static ( int Version, int IntroducedIn ) ReadVersion( byte[] json )
    {
        try
        {
            using var document = JsonDocument.Parse( json, new JsonDocumentOptions
            {
                AllowDuplicateProperties = false
            } );
            if ( document.RootElement is { ValueKind: JsonValueKind.Object } root && root.TryGetProperty( VersionMember, out var member ) &&
                member.ValueKind == JsonValueKind.Number && member.TryGetInt32( out var version ) )
            {
                return ( version, HasIdentifiers( root ) || HasMember( root, CorrespondencesMember, RelationMember ) ? ReferenceSystemLibrary.CurrentVersion
                    : root.TryGetProperty( CorrespondencesMember, out _ ) || HasSides( root ) ? ReferenceSystemLibrary.CorrespondenceVersion
                    : ReferenceSystemLibrary.FirstVersion );
            }
        }
        catch ( JsonException error )
        {
            throw new InvalidDataException( ErrorText.Format( ReferencesErrors.MalformedReferenceSystems, error.Path ?? "$" ), error );
        }

        throw new InvalidDataException( ReferencesErrors.InvalidReferenceSystems );
    }

    private static bool HasSides( JsonElement root ) => HasMember( root, CoordinatesMember, SideMember );

    private static bool HasIdentifiers( JsonElement root ) => HasMember( root, SourcesMember, IdentifierMember );

    /// <summary>Whether an item of the array <paramref name="array"/> states <paramref name="member"/>.</summary>
    private static bool HasMember( JsonElement root, string array, string member ) => root.TryGetProperty( array, out var items ) && items.ValueKind == JsonValueKind.Array &&
        items.EnumerateArray().Any( item => item.ValueKind == JsonValueKind.Object && item.TryGetProperty( member, out _ ) );

    [ JsonSourceGenerationOptions( WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true, AllowDuplicateProperties = false ) ]
    [ JsonSerializable( typeof( ReferenceSystemLibrary ) ) ]
    private sealed partial class ReferenceSystemJson : JsonSerializerContext;
}
