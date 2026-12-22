using System.IO.Compression;
using System.Security.Cryptography;

namespace Vipl.BookProof.ModuleBuild;

// #703. Only pair the SDK reference assembly with the exact implementation that got packed.
// A retest, a package with extra assets or a nonstandard project layout can lack this optional proof.
internal sealed record ReferenceProof( string Assembly, string Implementation, string Contract )
{
    internal static ReferenceProof? Read( string root, Module module, string package, string revision )
    {
        if ( module.Assets is not [ var asset ] || !asset.StartsWith( "lib/net11.0/", StringComparison.Ordinal )
            || !asset.EndsWith( ".dll", StringComparison.Ordinal ) )
        {
            return null;
        }
        var file = Path.GetFileName( asset );
        var directory = Path.GetDirectoryName( Path.Combine( root, module.Project ) )!;
        var implementation = Path.Combine( directory, "bin", "Release", "net11.0", file );
        var reference = Path.Combine( directory, "obj", "Release", "net11.0", "ref", file );
        if ( !File.Exists( reference ) || !File.Exists( implementation ) )
            return null;

        using var archive = ZipFile.OpenRead( package );
        using var stream = archive.GetEntry( asset )!.Open();
        var hash = Convert.ToHexStringLower( SHA256.HashData( stream ) );
        if ( hash != PackageVerifier.Hash( implementation ) )
            return null;

        try
        {
            return new ReferenceProof( file, hash, InspectionMetadata.Reference( reference, revision ) );
        }
        catch ( BadImageFormatException )
        {
            // Non-managed reference assets require an exact content comparison.
            return null;
        }
    }
}
