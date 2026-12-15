using System.Text.Json.Serialization;

namespace Vipl.BookProof.Formatting.Tests;

internal sealed partial class FormattingSuite
{
    // TD-75 (#621): the checks serialize through generated metadata like the product does. This context serves the
    // design checks that compare the styles of two designs as JSON.
    [ JsonSerializable( typeof( ImmutableArray<NamedStyleSnapshot> ) ) ]
    private sealed partial class FixtureJson : JsonSerializerContext;
}
