using System.Text.Json;
using System.Text.Json.Serialization;
using Vipl.BookProof.References.Localization;

namespace Vipl.BookProof.References;

/// <summary>
/// The project archive entry that holds the reference systems (docs/design/reference-coordinates.md). It is written only for a library
/// that defines something, with a source-generated serializer, so the same library always writes the same bytes. Reading is strict:
/// an unsupported version, a malformed or duplicate member and an invalid library fail loading the project with a localized error.
/// Version 1 (#606), version 2 (#607), version 3 (#609) and version 4 (#686) entries are migrated to the current version (#686) when
/// they are read and written as the current version.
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
    private const string ProvenanceMember = "provenance";
    private const string RegionMember = "region";

    internal static byte[] Write( ReferenceSystemLibrary library ) => JsonSerializer.SerializeToUtf8Bytes( library, ReferenceSystemJson.Default.ReferenceSystemLibrary );

    internal static ReferenceSystemLibrary Read( byte[] json )
    {
        var ( version, introducedIn ) = ReadVersion( json );
        if ( version is not ( ReferenceSystemLibrary.FirstVersion or ReferenceSystemLibrary.ProvenanceVersion or ReferenceSystemLibrary.CorrespondenceVersion
            or ReferenceSystemLibrary.IdentifierVersion or ReferenceSystemLibrary.CurrentVersion ) )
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
    /// without sides and correspondences, a version 3 library (#609) those of version 4 without source identifiers, and a version 4
    /// library (#686) those of version 5 without scan rectangles: each is read as the current version with every coordinate on the
    /// revision where it states no side, which was the only text an anchor could name, no correspondence where it states none, no source
    /// identifier and no scan rectangle. A member of a later version in an earlier entry is malformed rather than adopted.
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
    /// version that introduced a member the entry writes: a provenance's scan rectangle (5), a source identifier or a correspondence's
    /// relation (4), or a coordinate's side or the correspondences (3).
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
                return ( version, HasRegions( root ) ? ReferenceSystemLibrary.CurrentVersion
                    : HasIdentifiers( root ) || HasMember( root, CorrespondencesMember, RelationMember ) ? ReferenceSystemLibrary.IdentifierVersion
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

    /// <summary>Whether the provenance of a coordinate or of a correspondence states a scan rectangle.</summary>
    private static bool HasRegions( JsonElement root ) => new[] { CoordinatesMember, CorrespondencesMember }
        .SelectMany( array => Objects( root, array ) )
        .Any( item => item.TryGetProperty( ProvenanceMember, out var provenance ) && provenance.ValueKind == JsonValueKind.Object && provenance.TryGetProperty( RegionMember, out _ ) );

    /// <summary>Whether an item of the array <paramref name="array"/> states <paramref name="member"/>.</summary>
    private static bool HasMember( JsonElement root, string array, string member ) => Objects( root, array ).Any( item => item.TryGetProperty( member, out _ ) );

    /// <summary>The objects in the array <paramref name="array"/> of the entry, or none when it states no such array.</summary>
    private static IEnumerable<JsonElement> Objects( JsonElement root, string array ) => root.TryGetProperty( array, out var items ) && items.ValueKind == JsonValueKind.Array
        ? items.EnumerateArray().Where( item => item.ValueKind == JsonValueKind.Object )
        : [];

    [ JsonSourceGenerationOptions( WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true, AllowDuplicateProperties = false ) ]
    [ JsonSerializable( typeof( ReferenceSystemLibrary ) ) ]
    private sealed partial class ReferenceSystemJson : JsonSerializerContext;
}
