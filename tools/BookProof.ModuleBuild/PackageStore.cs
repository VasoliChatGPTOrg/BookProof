using System.Text.Json;

namespace Vipl.BookProof.ModuleBuild;

internal sealed partial class PackageStore( string root, ModulePlan plan, string? restored = null )
{
    private const string LockName = "composition.lock.json";
    private readonly PackageVerifier _verifier = new( root );
    private readonly string _work = Path.Combine( root, ".bookproof", "modules" );
    private readonly string _cache = Path.Combine( root, ".bookproof", "module-cache" );

    /// <summary>The folder that NuGet unpacks packages into and takes them from again.</summary>
    private readonly string _restored = restored ?? Environment.GetEnvironmentVariable( "NUGET_PACKAGES" ) ??
        Path.Combine( Environment.GetFolderPath( Environment.SpecialFolder.UserProfile ), ".nuget", "packages" );

    internal Composition Materialize( string? incoming = null )
    {
        var destination = Path.Combine( _work, LockName );
        Directory.CreateDirectory( _work );
        File.Delete( destination );
        var locked = incoming is null ? null : JsonSerializer.Deserialize(
            File.ReadAllBytes( Path.Combine( incoming, LockName ) ), BuildJson.Default.Composition )
            ?? throw new InvalidDataException( "Missing composition lock" );
        if ( locked is not null && ( locked.Schema != 1 || locked.Modules.Length != plan.Modules.Length ) )
        {
            throw new InvalidDataException( "Composition does not match this checkout" );
        }

        var feed = Path.Combine( _work, "feed" );
        Directory.CreateDirectory( feed );
        var packages = new Dictionary<string, LockedModule>( StringComparer.Ordinal );
        foreach ( var module in plan.Modules )
        {
            var dependencies = Dependencies( module, packages );
            var source = incoming is null ? _cache : Path.Combine( incoming, "feed" );
            var package = Path.Combine( source, module.FileName );
            var evidence = locked is null ? Receipt( package ) : FromLock( locked.Modules[ packages.Count ], module );
            packages.Add( module.Id, Verify( module, package, evidence, dependencies ) );
            File.Copy( package, Path.Combine( feed, module.FileName ), true );
            DropStale( module, packages[ module.Id ].Sha256 );
        }

        ModuleFiles.Write( root, _work, plan );
        var result = new Composition( 1, [ .. packages.Values ] );
        File.WriteAllBytes( destination, JsonSerializer.SerializeToUtf8Bytes( result, BuildJson.Default.Composition ) );
        return result;
    }

    // #663. NuGet asks no source for a version that it has already unpacked, so source mapping does not apply there. Another build
    // of the same module version can have other bytes, and a module tested against those would prove nothing about the feed.
    private void DropStale( Module module, string verified )
    {
        var folder = Path.Combine( _restored, module.Id.ToLowerInvariant(), module.Version.ToLowerInvariant() );
        var archive = Path.Combine( folder, module.FileName.ToLowerInvariant() );
        if ( Directory.Exists( folder ) && ( !File.Exists( archive ) || PackageVerifier.Hash( archive ) != verified ) )
        {
            Directory.Delete( folder, true );
        }
    }

    private static Dictionary<string, string> Dependencies( Module module, Dictionary<string, LockedModule> packages )
    {
        var hashes = new Dictionary<string, string>( StringComparer.Ordinal );
        foreach ( var ( id, version ) in module.ResolvedDependencies )
        {
            if ( !packages.TryGetValue( id, out var dependency ) || dependency.Version != version )
            {
                throw new InvalidDataException( $"Missing dependency {id} {version}" );
            }

            hashes[ id ] = dependency.Sha256;
            foreach ( var pair in dependency.TestedDependencies )
            {
                hashes[ pair.Key ] = pair.Value;
            }
        }
        return hashes;
    }

    private static bool Same( Dictionary<string, string> left, Dictionary<string, string> right ) =>
        left.Count == right.Count && left.All( pair => right.TryGetValue( pair.Key, out var value ) && value == pair.Value );

    private static Evidence FromLock( LockedModule locked, Module module )
    {
        if ( locked.Id != module.Id || locked.Version != module.Version || locked.Package != module.FileName ||
            !Same( locked.Dependencies, module.ResolvedDependencies ) )
        {
            throw new InvalidDataException( $"Unexpected composition entry for {module.Id}" );
        }
        return new Evidence( locked.Fingerprint, locked.Sha256, locked.SourceCommit, locked.TestedDependencies );
    }

    private static Evidence Receipt( string package ) =>
        JsonSerializer.Deserialize( File.ReadAllBytes( package + ".json" ), BuildJson.Default.Evidence )
        ?? throw new InvalidDataException( $"Missing receipt for {package}" );

    private LockedModule Verify( Module module, string package, Evidence evidence, Dictionary<string, string> dependencies )
    {
        if ( evidence.Fingerprint != module.Fingerprint )
        {
            throw new InvalidDataException( $"Invalid test evidence for {module.Id}" );
        }
        VerifyBinary( module, package, evidence, dependencies );
        return new LockedModule( module.Id, module.Version, module.ResolvedDependencies, module.FileName,
            module.Fingerprint, evidence.Sha256, evidence.SourceCommit, dependencies );
    }

    private void VerifyBinary( Module module, string package, Evidence evidence, Dictionary<string, string> dependencies )
    {
        if ( !Same( evidence.TestedDependencies, dependencies ) ||
            evidence.Sha256 != PackageVerifier.Hash( package ) )
        {
            throw new InvalidDataException( $"Invalid package evidence for {module.Id}" );
        }
        _verifier.Verify( package, module, evidence.SourceCommit );
    }
}
