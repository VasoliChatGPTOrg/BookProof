using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Vipl.BookProof.TestFixtures;

// #650, #656. The workspace and comparison report contracts share the same independent JSON reference.
public abstract partial class BookFixtureSuite
{
    /// <summary>
    /// The reflection serializer as the independent reference of a generated JSON contract (TD-52, #499; TD-75, #621). A
    /// generated context must write exactly what reflection writes with the same options, which a comparison of generated
    /// output with itself cannot show, so these members deliberately serialize by reflection.
    /// </summary>
    protected static class ReflectionReference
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
