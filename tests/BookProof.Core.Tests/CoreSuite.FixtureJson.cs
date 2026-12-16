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
    [ JsonSerializable( typeof( NamedWorkspaceLayout ) ) ]
    [ JsonSerializable( typeof( NamedWorkspaceLayout[] ) ) ]
    [ JsonSerializable( typeof( OptimizationMetadata ) ) ]
    private sealed partial class FixtureJson : JsonSerializerContext;
}
