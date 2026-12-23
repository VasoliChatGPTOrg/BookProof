using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace Vipl.BookProof.ModuleBuild;

// #703. Only pair the SDK reference assembly with the exact implementation that got packed.
// A retest, a package with extra code or a nonstandard project layout can lack this optional proof.
internal sealed record ReferenceProof( string Assembly, string Implementation, string Contract, BindingSurface? Surface = null )
{
    internal static ReferenceProof? Read( string root, Module module, string package, string revision )
    {
        if ( module.Assets is not [ var asset, .. ] || !asset.StartsWith( "lib/net11.0/", StringComparison.Ordinal )
            || !asset.EndsWith( ".dll", StringComparison.Ordinal ) )
        {
            return null;
        }
        var file = Path.GetFileName( asset );
        var satellite = Path.GetFileNameWithoutExtension( file ) + ".resources.dll";
        if ( module.Assets.Skip( 1 ).Any( path => path != $"lib/net11.0/sr-Latn/{satellite}" && path != $"lib/net11.0/sr-Cyrl/{satellite}" ) )
            return null;

        var directory = Path.GetDirectoryName( Path.Combine( root, module.Project ) )!;
        var implementation = Path.Combine( directory, "bin", "Release", "net11.0", file );
        var reference = Path.Combine( directory, "obj", "Release", "net11.0", "ref", file );

        using var archive = ZipFile.OpenRead( package );
        using var stream = archive.GetEntry( asset )!.Open();
        var hash = Convert.ToHexStringLower( SHA256.HashData( stream ) );
        var rebound = Path.Combine( root, ".bookproof", "modules", "rebound.json" );
        if ( File.Exists( rebound ) )
        {
            var previous = JsonSerializer.Deserialize( File.ReadAllBytes( rebound ), BuildJson.Default.ReferenceProof );
            return previous?.Assembly == file && previous.Implementation == hash ? previous : null;
        }
        if ( !File.Exists( reference ) || !File.Exists( implementation ) || hash != PackageVerifier.Hash( implementation ) )
            return null;

        try
        {
            return new ReferenceProof( file, hash, InspectionMetadata.Reference( reference, revision ), BindingSurface.Capture( directory, module ) );
        }
        catch ( BadImageFormatException )
        {
            // Non-managed reference assets require an exact content comparison.
            return null;
        }
    }
}
