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
            if ( !prepare )
                continue;

            File.Copy( path, Path.Combine( Feed, entry.FileName ), true );
            DropStale( entry, evidence.Sha256 );
        }
        var hashes = Dependencies( module, verified );
        if ( !prepare )
            return hashes;

        ModuleFiles.Write( root, _work, plan );
        WriteScope( "source", [ module.Project ] );
        WriteScope( "tests", module.Tests.Select( item => item.Project ) );
        return hashes;
    }

    private void WriteScope( string scope, IEnumerable<string> projects )
    {
        var path = Path.Combine( _work, $"Inspect.{scope}.slnx" );
        new XElement( "Solution", projects.Select( project => new XElement( "Project", new XAttribute( "Path", "../../" + project ) ) ) ).Save( path );
        File.Copy( Path.Combine( root, "BookProof.slnx.DotSettings" ), path + ".DotSettings", true );
    }

    private string SelectedCandidate( Module module ) =>
        Path.Combine( root, ".bookproof", "module-upstream", "candidates", module.FileName );

    internal bool Cached( Module module )
    {
        var path = Path.Combine( _cache, module.FileName );
        if ( !File.Exists( path ) || !File.Exists( path + ".json" ) )
            return false;
        var dependencies = Upstream( module, false );
        var cached = PreviousBinary( module, path, dependencies );
        if ( cached is null || cached.Fingerprint != module.Fingerprint )
            return false;

        // A test-only change retains consumers verified against the selected archive. Another build of the
        // same source can have a different NuGet hash, even when its version and test fingerprint match.
        var selected = SelectedCandidate( module );
        return !File.Exists( selected ) || PreviousBinary( module, selected, dependencies )?.Sha256 == cached.Sha256;
    }

    internal string? Retest( Module module )
    {
        var path = SelectedCandidate( module );
        if ( !File.Exists( path ) )
        {
            path = Path.Combine( _cache, module.FileName );
        }
        if ( !File.Exists( path ) || !File.Exists( path + ".json" ) )
            return null;
        var receipt = PreviousBinary( module, path, Upstream( module, false ) );
        if ( receipt is null )
            return null;
        File.Copy( path, Path.Combine( Feed, module.FileName ), true );
        // #675, #703. A test-only run has no local reference build. Promotion checks the
        // previous proof against the packed DLL just as it does for a dependency rebind.
        var proof = Path.Combine( _work, "rebound.json" );
        if ( receipt.Reference is { } reference )
        {
            File.WriteAllBytes( proof, JsonSerializer.SerializeToUtf8Bytes( reference, BuildJson.Default.ReferenceProof ) );
        }
        else
        {
            File.Delete( proof );
        }
        return receipt.SourceCommit;
    }

    internal string Candidate( Module module, string commit )
    {
        var package = Path.Combine( Feed, module.FileName );
        _verifier.Verify( package, module, commit );
        var hash = PackageVerifier.Hash( package );
        DropStale( module, hash );
        return hash;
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
        var receipt = new Evidence( module.Fingerprint, candidate, commit, dependencies, module.Binary, ReferenceProof.Read( root, module, path, commit ) );
        File.WriteAllBytes( path + ".json", JsonSerializer.SerializeToUtf8Bytes( receipt, BuildJson.Default.Evidence ) );
    }
}
