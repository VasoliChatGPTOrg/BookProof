using System.Text.Json;
using System.Text.Json.Serialization;

namespace Vipl.BookProof.Formatting.Tests;

public sealed partial class FormattingSuite
{
    // TD-75 (#621): the checks serialize through generated metadata like the product does. This context serves the
    // design checks that compare the styles of two designs as JSON.
    [ JsonSerializable( typeof( ImmutableArray<NamedStyleSnapshot> ) ) ]
    [ JsonSerializable( typeof( OptimizationMetadata ) ) ]
    private sealed partial class FixtureJson : JsonSerializerContext;
    /// <summary>Generated metadata with the web defaults, in which a style library writes its styles.</summary>
    [ JsonSourceGenerationOptions( JsonSerializerDefaults.Web ) ]
    [ JsonSerializable( typeof( NamedStyle ) ) ]
    private sealed partial class WebFixtureJson : JsonSerializerContext;
}
