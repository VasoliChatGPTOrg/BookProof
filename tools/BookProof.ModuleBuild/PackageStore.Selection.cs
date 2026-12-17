using System.Text.Json;

namespace Vipl.BookProof.ModuleBuild;

internal sealed partial class PackageStore
{
    /// <summary>Verify the previous batch before scheduling jobs. Missing dependencies force a new worker.</summary>
    internal Dictionary<string, string> SelectPackages()
    {
        var selected = new Dictionary<string, string>( StringComparer.Ordinal );
        var verified = new Dictionary<string, LockedModule>( StringComparer.Ordinal );
        foreach ( var module in plan.Modules )
        {
            var path = Path.Combine( _cache, module.FileName );
            if ( !File.Exists( path ) || !File.Exists( path + ".json" ) ||
                !module.ResolvedDependencies.Keys.All( verified.ContainsKey ) )
                continue;
            var dependencies = Dependencies( module, verified );
            var receipt = PreviousBinary( module, path, dependencies );
            if ( receipt is null )
                continue;
            var retest = receipt.Fingerprint != module.Fingerprint;
            var folder = Path.Combine( root, ".bookproof", "ready" );
            if ( retest )
            {
                folder = Path.Combine( folder, "candidates" );
            }
            Directory.CreateDirectory( folder );
            var target = Path.Combine( folder, module.FileName );
            File.Copy( path, target );
            File.Copy( path + ".json", target + ".json" );
            verified.Add( module.Id, new LockedModule( module.Id, module.Version, module.ResolvedDependencies,
                module.FileName, receipt.Fingerprint, receipt.Sha256, receipt.SourceCommit, dependencies ) );
            selected.Add( module.Id, retest ? "retest" : "verified" );
        }
        return selected;
    }

    private Evidence? PreviousBinary( Module module, string path, Dictionary<string, string> dependencies )
    {
        try
        {
            var receipt = Receipt( path );
            if ( module.Binary is not { Length: 64 } || module.Binary != receipt.Binary )
                return null;
            VerifyBinary( module, path, receipt, dependencies );
            return receipt;
        }
        catch ( Exception error ) when ( error is JsonException or InvalidDataException or IOException or InvalidOperationException or System.Xml.XmlException )
        {
            Console.Error.WriteLine( $"Rejected cached package {module.Id}: {error.Message}" );
            return null;
        }
    }
}
