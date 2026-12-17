using System.Text.Json;
using System.Xml.Linq;

namespace Vipl.BookProof.ModuleBuild;

internal sealed partial class PackageStore
{
    private string Feed => Path.Combine( _work, "feed" );

    internal Dictionary<string, string> Upstream( Module module, bool prepare )
    {
        var required = new HashSet<string>( StringComparer.Ordinal );
        var pending = new Stack<string>( module.ResolvedDependencies.Keys );
        var byId = plan.Modules.ToDictionary( item => item.Id );
        while ( pending.TryPop( out var name ) )
        {
            if ( !required.Add( name ) )
            {
                continue;
            }
            foreach ( var dependency in byId[ name ].ResolvedDependencies.Keys )
            {
                pending.Push( dependency );
            }
        }

        var verified = new Dictionary<string, LockedModule>( StringComparer.Ordinal );
        if ( prepare )
        {
            Directory.CreateDirectory( Feed );
        }
        foreach ( var entry in plan.Modules.Where( item => required.Contains( item.Id ) ) )
        {
            var path = Path.Combine( root, ".bookproof", "module-upstream", entry.FileName );
            var evidence = Receipt( path );
            var dependencies = Dependencies( entry, verified );
            verified.Add( entry.Id, Verify( entry, path, evidence, dependencies ) );
            if ( prepare )
            {
                File.Copy( path, Path.Combine( Feed, entry.FileName ), true );
            }
        }
        var hashes = Dependencies( module, verified );
        if ( prepare )
        {
            ModuleFiles.Write( root, _work, plan );
            WriteScope( "source", [ module.Project ] );
            WriteScope( "tests", module.Tests.Select( item => item.Project ) );
        }
        return hashes;
    }

    private void WriteScope( string scope, IEnumerable<string> projects )
    {
        var path = Path.Combine( _work, $"Inspect.{scope}.slnx" );
        new XElement( "Solution", projects.Select( project => new XElement( "Project", new XAttribute( "Path", "../../" + project ) ) ) ).Save( path );
        File.Copy( Path.Combine( root, "BookProof.slnx.DotSettings" ), path + ".DotSettings", true );
    }

    internal bool Cached( Module module ) => CachedPackage( module, false ) is not null;

    internal string? Retest( Module module ) => CachedPackage( module, true );

    private string? CachedPackage( Module module, bool retest )
    {
        var path = Path.Combine( _cache, module.FileName );
        if ( !File.Exists( path ) || !File.Exists( path + ".json" ) )
        {
            return null;
        }
        var dependencies = Upstream( module, false );
        try
        {
            var receipt = Receipt( path );
            if ( retest )
            {
                if ( module.Binary is not { Length: 64 } || module.Binary != receipt.Binary )
                    return null;
                // A prior test run can qualify only the immutable package for a fresh test run.
                VerifyBinary( module, path, receipt, dependencies );
                File.Copy( path, Path.Combine( Feed, module.FileName ), true );
            }
            else
            {
                Verify( module, path, receipt, dependencies );
            }
            return receipt.SourceCommit;
        }
        catch ( Exception error ) when ( error is JsonException or InvalidDataException or IOException or InvalidOperationException or System.Xml.XmlException )
        {
            Console.Error.WriteLine( $"Rejected cached package {module.Id}: {error.Message}" );
            return null;
        }
    }

    internal string Candidate( Module module, string commit )
    {
        var package = Path.Combine( Feed, module.FileName );
        _verifier.Verify( package, module, commit );
        return PackageVerifier.Hash( package );
    }

    internal void Promote( Module module, string commit, string expectedHash )
    {
        var dependencies = Upstream( module, false );
        foreach ( var ( id, hash ) in dependencies )
        {
            var file = plan.Modules.Single( item => item.Id == id ).FileName;
            if ( PackageVerifier.Hash( Path.Combine( Feed, file ) ) != hash )
            {
                throw new InvalidDataException( $"Dependency changed during testing: {id}" );
            }
        }
        var candidate = Candidate( module, commit );
        if ( candidate != expectedHash )
        {
            throw new InvalidDataException( $"Package changed during testing: {module.Id}" );
        }
        Directory.CreateDirectory( _cache );
        var path = Path.Combine( _cache, module.FileName );
        File.Copy( Path.Combine( Feed, module.FileName ), path, true );
        var receipt = new Evidence( module.Fingerprint, candidate, commit, dependencies, module.Binary );
        File.WriteAllBytes( path + ".json", JsonSerializer.SerializeToUtf8Bytes( receipt, BuildJson.Default.Evidence ) );
    }
}
