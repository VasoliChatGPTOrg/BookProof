using System.Text.Json.Serialization;

namespace Vipl.BookProof.ModuleBuild;

internal sealed record TestProject( string Project );

internal sealed record Contract( string Id, string Project, string[] Dependencies );

internal sealed record Module( string Id,
    string Version,
    string Fingerprint,
    string Project,
    string[] Assets,
    TestProject[] Tests,
    Dictionary<string, string> ResolvedDependencies,
    string? Binary = null,
    string? Configuration = null )
{
    internal string FileName => $"{Id}.{Version}.nupkg";
}

internal sealed record ModulePlan( Module[] Modules, Contract[] Contracts );

[ JsonUnmappedMemberHandling( JsonUnmappedMemberHandling.Disallow ) ]
internal sealed record Evidence( string Fingerprint, string Sha256, string SourceCommit, Dictionary<string, string> TestedDependencies,
    string? Binary = null, ReferenceProof? Reference = null );

internal sealed record LockedModule( string Id, string Version, Dictionary<string, string> Dependencies, string Package,
    string Fingerprint, string Sha256, string SourceCommit, Dictionary<string, string> TestedDependencies );

internal sealed record Composition( int Schema, LockedModule[] Modules );

[ JsonSourceGenerationOptions( PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower, WriteIndented = true,
    RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true ) ]
[ JsonSerializable( typeof( Dictionary<string, string> ), TypeInfoPropertyName = "PackageHashes" ) ]
[ JsonSerializable( typeof( ModulePlan ) ) ]
[ JsonSerializable( typeof( Evidence ) ) ]
[ JsonSerializable( typeof( ReferenceProof ) ) ]
[ JsonSerializable( typeof( Composition ) ) ]
[ JsonSerializable( typeof( SymbolIndex ) ) ]
internal sealed partial class BuildJson : JsonSerializerContext;
