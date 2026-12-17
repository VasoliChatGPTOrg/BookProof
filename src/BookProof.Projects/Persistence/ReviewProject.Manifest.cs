using System.Text.Json;
using System.Text.Json.Serialization;
using Vipl.BookProof.Projects.Localization;

namespace Vipl.BookProof.Projects;

public sealed partial class ReviewProject
{
    public const int CurrentVersion = 2;

    public static JsonSerializerOptions JsonOptions => ProjectJson.Default.Options;

    private static readonly JsonSerializerOptions ProjectReadOptions = new( ProjectJson.Default.Options )
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        // A manifest that omits a required member or gives null where its annotation excludes it is malformed at that path.
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true
    };
    private const int LegacyVersion = 1;

    private static ProjectManifest ParseManifest( byte[] json )
    {
        ProjectManifest manifest;
        try
        {
            using var document = JsonDocument.Parse( json, new JsonDocumentOptions
            {
                AllowDuplicateProperties = false
            } );
            var root = document.RootElement;
            if ( root.ValueKind != JsonValueKind.Object )
            {
                throw new InvalidDataException( ProjectsErrors.TheProjectManifestMustBeAJSONObject );
            }

            var members = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
            JsonElement version = default;
            foreach ( var member in root.EnumerateObject() )
            {
                if ( !members.Add( member.Name ) )
                {
                    throw new InvalidDataException( ErrorText.Format( ProjectsErrors.ProjectManifestContainsADuplicateField, member.Name ) );
                }

                if ( member.Name.Equals( nameof( ProjectManifest.Version ), StringComparison.OrdinalIgnoreCase ) )
                {
                    version = member.Value;
                }
            }
            if ( version.ValueKind != JsonValueKind.Number || !version.TryGetInt32( out var number ) )
            {
                throw new InvalidDataException( ProjectsErrors.ProjectVersionIsMissingOrInvalidBookProofSupportsProject );
            }

            if ( number is not ( LegacyVersion or CurrentVersion ) )
            {
                throw new InvalidDataException( ErrorText.Format( ProjectsErrors.ProjectVersionIsUnsupportedThisBookProofSupportsVersions1, number ) );
            }

            manifest = JsonSerializer.Deserialize( json, ProjectReadOptions.GetTypeInfo<ProjectManifest>() ) ?? throw new InvalidDataException( ProjectsErrors.InvalidProjectManifest );
        }
        catch ( JsonException ex )
        {
            throw new InvalidDataException( ErrorText.Format( ProjectsErrors.ProjectManifestIsIncompatibleOrMalformedAtTheProject, ex.Path ?? "$" ), ex );
        }
        if ( SavedEntries.HasNullEntry( manifest.Reviewed ) )
        {
            throw new InvalidDataException( ProjectsErrors.ProjectReviewStateIsMissingOrInvalidOptionsProfile );
        }

        if ( !Enum.IsDefined( manifest.Options.Scope ) || !Enum.IsDefined( manifest.Options.Granularity ) )
        {
            throw new InvalidDataException( ProjectsErrors.ProjectComparisonScopeIsUnsupportedTheProjectHasNot );
        }

        if ( SavedEntries.HasNullEntry( manifest.Mapping.Anchors ) )
        {
            throw new InvalidDataException( ProjectsErrors.ProjectPageMappingContainsANullCalibrationAnchorThe );
        }

        try
        {
            manifest.Profile.ValidateConfiguration();
        }
        catch ( InvalidDataException ex )
        {
            throw new InvalidDataException( ErrorText.Format( ProjectsErrors.ProjectValidationProfileIsInvalidTheProjectHasNot, ex.Message ), ex );
        }
        return manifest;
    }

    internal sealed record ProjectManifest( int Version,
        string? BeforeName,
        string? AfterName,
        string? PdfName,
        int PdfPage,
        CompareOptions Options,
        ValidationProfile Profile,
        PageMapping Mapping,
        HashSet<string> Reviewed,
        JsonElement? Workspace = null,
        List<PdfReferenceRegion>? PdfRegions = null,
        List<PdfVerification>? PdfVerifications = null )
    {
        [ JsonExtensionData ]
        public Dictionary<string, JsonElement>? AdditionalSettings { get; init; }
    }
}

/// <summary>
/// Generated metadata for <see cref="ValidationProfile.JsonOptions"/>: the profile, the workspace settings and the project
/// manifest that holds both. The name set converter reads and writes <see cref="string"/> arrays, and the saved entry lists
/// of the workspace settings read and write their entry types, so the context declares those too.
/// </summary>
[ JsonSourceGenerationOptions( WriteIndented = true, PropertyNameCaseInsensitive = true, Converters = [ typeof( ProfileNameSetConverter ) ] ) ]
[ JsonSerializable( typeof( ValidationProfile ) ) ]
[ JsonSerializable( typeof( WorkspaceState ) ) ]
[ JsonSerializable( typeof( ReviewProject.ProjectManifest ) ) ]
[ JsonSerializable( typeof( ProjectModuleSection ) ) ]
[ JsonSerializable( typeof( string[] ) ) ]
[ JsonSerializable( typeof( ProofingIgnoreRule ) ) ]
[ JsonSerializable( typeof( ProofingExclusion ) ) ]
[ JsonSerializable( typeof( ProofingRuleSetting ) ) ]
[ JsonSerializable( typeof( BookBookmark ) ) ]
[ JsonSerializable( typeof( ReadingAnnotation ) ) ]
[ JsonSerializable( typeof( InkStroke ) ) ]
[ JsonSerializable( typeof( DocumentSplitView ) ) ]
internal sealed partial class ProjectJson : JsonSerializerContext;
