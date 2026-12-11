using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Vipl.BookProof.Tests;

// TD-75 (#621), acceptance "enable trim, single-file and AOT analyzers ... with narrowly justified exceptions only": the
// checks serialize through generated metadata like the product does. A saved workspace is read and written with the
// project's own metadata, values the checks compare or inspect with default options go through FixtureJson, and only the
// checks that compare a generated contract with the reflection serializer use reflection, through ReflectionReference.
internal sealed partial class CoreSuite
{
    /// <summary>The project's generated metadata for a saved workspace, which <see cref="ReviewProject"/> reads and writes.</summary>
    private static readonly JsonTypeInfo<WorkspaceState> WorkspaceJson = ValidationProfile.JsonOptions.GetTypeInfo<WorkspaceState>();

    /// <summary>Generated metadata, with the default options, for the values the checks compare or inspect as JSON.</summary>
    [ JsonSerializable( typeof( string ) ) ]
    [ JsonSerializable( typeof( ImmutableArray<NamedStyleSnapshot> ) ) ]
    [ JsonSerializable( typeof( InspectionRow ) ) ]
    [ JsonSerializable( typeof( SourceLanguageTarget ) ) ]
    [ JsonSerializable( typeof( NamedWorkspaceLayout ) ) ]
    [ JsonSerializable( typeof( NamedWorkspaceLayout[] ) ) ]
    [ JsonSerializable( typeof( OptimizationMetadata ) ) ]
    private sealed partial class FixtureJson : JsonSerializerContext;

    /// <summary>Generated metadata with the web defaults, in which a style library writes its styles.</summary>
    [ JsonSourceGenerationOptions( JsonSerializerDefaults.Web ) ]
    [ JsonSerializable( typeof( NamedStyle ) ) ]
    private sealed partial class WebFixtureJson : JsonSerializerContext;

    /// <summary>
    /// The reflection serializer as the independent reference of a generated JSON contract (TD-52, #499; TD-75, #621). A
    /// generated context must write exactly what reflection writes with the same options, which a comparison of generated
    /// output with itself cannot show, so these members deliberately serialize by reflection.
    /// </summary>
    private static class ReflectionReference
    {
        private const string Justification = "The reflection serializer is the reference that generated JSON contracts are compared with (TD-52, #499; " +
                                             "TD-75, #621). The test executable runs on the JIT with every member present and is never trimmed, published " +
                                             "as a single file or compiled ahead of time.";

        [ UnconditionalSuppressMessage( "Trimming", "IL2026:RequiresUnreferencedCode", Justification = Justification ) ]
        [ UnconditionalSuppressMessage( "AOT", "IL3050:RequiresDynamicCode", Justification = Justification ) ]
        public static string Serialize<T>( T value, JsonSerializerOptions options ) => JsonSerializer.Serialize( value, options );

        [ UnconditionalSuppressMessage( "Trimming", "IL2026:RequiresUnreferencedCode", Justification = Justification ) ]
        [ UnconditionalSuppressMessage( "AOT", "IL3050:RequiresDynamicCode", Justification = Justification ) ]
        public static byte[] SerializeToUtf8Bytes<T>( T value, JsonSerializerOptions? options = null ) => JsonSerializer.SerializeToUtf8Bytes( value, options );

        [ UnconditionalSuppressMessage( "Trimming", "IL2026:RequiresUnreferencedCode", Justification = Justification ) ]
        [ UnconditionalSuppressMessage( "AOT", "IL3050:RequiresDynamicCode", Justification = Justification ) ]
        public static JsonNode? SerializeToNode<T>( T value, JsonSerializerOptions options ) => JsonSerializer.SerializeToNode( value, options );

        /// <summary>The enum converter of the reflection options, which creates its converters for each enum type at run time.</summary>
        [ UnconditionalSuppressMessage( "AOT", "IL3050:RequiresDynamicCode", Justification = Justification ) ]
        public static JsonStringEnumConverter EnumNames( JsonNamingPolicy namingPolicy ) => new( namingPolicy );
    }
}
