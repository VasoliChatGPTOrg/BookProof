using System.IO.Compression;
using System.Xml.Linq;

namespace Vipl.BookProof.ModuleBuild;

internal sealed partial class PackageStore
{
    // #703. Keep the original binary and source commit. Only NuGet metadata follows the new dependency lock.
    internal void Bind( Module module, string commit, string hash )
    {
        var source = Path.Combine( root, ".bookproof", "semantic-cache", "binary.nupkg" );
        if ( PackageVerifier.Hash( source ) != hash )
        {
            throw new InvalidDataException( "Cached binary package changed." );
        }
        var target = Path.Combine( Feed, module.FileName );
        File.Copy( source, target, true );
        try
        {
            using ( var archive = ZipFile.Open( target, ZipArchiveMode.Update ) )
            {
                var manifest = archive.Entries.Single( entry => entry.FullName.EndsWith( ".nuspec", StringComparison.OrdinalIgnoreCase ) );
                foreach ( var properties in archive.Entries.Where( entry => entry.FullName.EndsWith( ".psmdcp", StringComparison.OrdinalIgnoreCase ) ) )
                {
                    Rewrite( properties, module, false );
                }
                Rewrite( manifest, module, true );
            }
            _verifier.Verify( target, module, commit );
        }
        catch
        {
            File.Delete( target );
            throw;
        }
    }

    private static void Rewrite( ZipArchiveEntry entry, Module module, bool manifest )
    {
        using var stream = entry.Open();
        var package = XElement.Load( stream );
        var ns = package.Name.Namespace;
        var metadata = !manifest ? package : package.Elements( ns + "metadata" ).Single();
        metadata.Elements( ns + "version" ).Single().Value = module.Version;
        foreach ( var dependency in metadata.Elements( ns + "dependencies" ).Descendants( ns + "dependency" ) )
        {
            if ( module.ResolvedDependencies.TryGetValue( ( string? ) dependency.Attribute( "id" ) ?? "", out var version ) )
            {
                dependency.SetAttributeValue( "version", $"[{version}]" );
            }
        }
        stream.SetLength( 0 );
        stream.Position = 0;
        package.Save( stream );
    }
}
