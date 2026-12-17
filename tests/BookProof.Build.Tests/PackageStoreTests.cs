using System.IO.Compression;
using System.Text.Json;
using System.Xml.Linq;
using Vipl.BookProof.ModuleBuild;
using Xunit;

namespace Vipl.BookProof.Build.Tests;

// #663, #666. Exercise actual NuGet archives, the composition lock and regenerated MSBuild inputs.
public sealed class PackageStoreTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory( "module-composition-" );
    private const string Commit = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string Version = "1.0.0-ci.h1234";
    private readonly Module _producer = CreateModule( "Producer", [] );
    private readonly Module _consumer = CreateModule( "Consumer", new Dictionary<string, string>
    {
        [ "BookProof.Module.Producer" ] = Version
    } );
    private readonly PackageStore _store;

    private string Work => Path.Combine( _root.FullName, ".bookproof", "modules" );

    private string Cache => Path.Combine( _root.FullName, ".bookproof", "module-cache" );

    public PackageStoreTests()
    {
        Directory.CreateDirectory( Cache );
        foreach ( var file in PackageVerifier.Documents.Append( "Directory.Build.props" ) )
        {
            var destination = Path.Combine( _root.FullName, file );
            Directory.CreateDirectory( Path.GetDirectoryName( destination )! );
            File.Copy( Path.Combine( Repository.Root, file ), destination );
        }
        var contract = new Contract( "bridge", "tests/Contract/Tests.csproj", [ _producer.Id, _consumer.Id ] );
        var solution = new XElement( "Solution",
            new[]
{
    _producer.Project, _consumer.Project, contract.Project,
    _producer.Tests.Single().Project, _consumer.Tests.Single().Project, "src/App/App.csproj"
}
            .Select( project => new XElement( "Project", new XAttribute( "Path", project ) ) ) );
        solution.Save( Path.Combine( _root.FullName, "BookProof.slnx" ) );
        _store = new PackageStore( _root.FullName, new ModulePlan( [ _producer, _consumer ], [ contract ] ) );
    }

    public void Dispose() => _root.Delete( true );
    // #666. A cache hit is valid only for the package actually tested against the current upstream bytes.
    [ Fact ]
    public void PromotionRequiresUnchangedCandidateAndUpstream()
    {
        PackagePair();
        File.Copy( Path.Combine( Repository.Root, "BookProof.slnx.DotSettings" ), Path.Combine( _root.FullName, "BookProof.slnx.DotSettings" ) );
        var upstream = Path.Combine( _root.FullName, ".bookproof", "module-upstream" );
        Directory.Move( Cache, upstream );
        var hashes = _store.Upstream( _consumer, true );
        Assert.Equal( _producer.Id, Assert.Single( hashes ).Key );
        Assert.False( _store.Cached( _consumer ) );
        var path = Path.Combine( Work, "feed", _consumer.FileName );
        File.Copy( Path.Combine( upstream, _consumer.FileName ), path );
        var hash = _store.Candidate( _consumer, Commit );
        Assert.Throws<InvalidDataException>( () => _store.Promote( _consumer, Commit, "other" ) );
        Assert.False( _store.Cached( _consumer ) );
        _store.Promote( _consumer, Commit, hash );
        Assert.True( _store.Cached( _consumer ) );
        File.AppendAllText( Path.Combine( Cache, _consumer.FileName ), "tampered" );
        Assert.False( _store.Cached( _consumer ) );
        File.AppendAllText( Path.Combine( Work, "feed", _producer.FileName ), "tampered" );
        Assert.Throws<InvalidDataException>( () => _store.Promote( _consumer, Commit, hash ) );
        Assert.False( _store.Cached( _consumer ) );
    }

    [ Fact ]
    public void RestoreIgnoresDownloadedBuildLogicAndLocksTheExactTestedPackages()
    {
        PackagePair();
        var result = _store.Materialize();
        var incoming = Path.Combine( _root.FullName, ".bookproof", "incoming" );
        Directory.Move( Work, incoming );
        File.WriteAllText( Path.Combine( incoming, "ModuleVersions.props" ), "untrusted" );
        var restored = _store.Materialize( incoming );
        Assert.Equal( result.Modules.Select( item => item.Sha256 ), restored.Modules.Select( item => item.Sha256 ) );
        var props = XElement.Load( Path.Combine( Work, "ModuleVersions.props" ) );
        Assert.Equal( [ _producer.Id, _consumer.Id ], props.Descendants( "PackageId" ).Select( element => element.Value ) );
        var targets = XElement.Load( Path.Combine( Work, "ModuleReferences.targets" ) );
        var producer = Assert.Single( targets.Descendants( "BookProofModuleReference" ), node => ( string? ) node.Attribute( "Update" ) == _producer.Id );
        Assert.Equal( $"[{Version}]", producer.Element( "Version" )?.Value );
        var condition = ( string? ) producer.Element( "BookProofAllowedDependency" )?.Attribute( "Condition" );
        Assert.Contains( "contract.bridge", condition );
        Assert.Contains( _consumer.Id, condition );
        var solution = XElement.Load( Path.Combine( Work, "BookProof.Integrated.slnx" ) );
        Assert.Equal( "../../src/App/App.csproj", ( string? ) Assert.Single( solution.Descendants( "Project" ) ).Attribute( "Path" ) );
        File.AppendAllText( Path.Combine( incoming, "feed", _consumer.FileName ), "tampered" );
        Assert.Throws<InvalidDataException>( () => _store.Materialize( incoming ) );
        Assert.False( File.Exists( Path.Combine( Work, "composition.lock.json" ) ) );
    }

    [ Theory ]
    [ InlineData( "commit" ) ]
    [ InlineData( "license" ) ]
    [ InlineData( "notice" ) ]
    [ InlineData( "asset" ) ]
    [ InlineData( "dependency" ) ]
    [ InlineData( "tested" ) ]
    [ InlineData( "duplicate" ) ]
    public void MatchingArchiveHashCannotOverrideInvalidEvidence( string defect )
    {
        PackagePair( defect );
        Assert.Throws<InvalidDataException>( () => _store.Materialize() );
        Assert.False( File.Exists( Path.Combine( Work, "composition.lock.json" ) ) );
    }

    private static Module CreateModule( string name, Dictionary<string, string> dependencies ) =>
        new( "BookProof.Module." + name, Version, name, $"src/{name}/Library.csproj", [ "lib/net11.0/Library.dll" ],
            [ new TestProject( $"tests/{name}/Tests.csproj" ) ], dependencies );

    private void PackagePair( string defect = "" )
    {
        var hash = Package( _producer, [], "" );
        Package( _consumer, new Dictionary<string, string>
        {
            [ _producer.Id ] = defect == "tested" ? "other" : hash
        }, defect );
    }

    private string Package( Module module, Dictionary<string, string> tested, string defect )
    {
        var path = Path.Combine( Cache, module.FileName );
        using ( var zip = ZipFile.Open( path, ZipArchiveMode.Create ) )
        {
            foreach ( var file in PackageVerifier.Documents )
            {
                var name = Path.GetFileName( file );
                if ( defect == "notice" && name == "THIRD-PARTY-NOTICES.md" )
                {
                    continue;
                }
                zip.CreateEntryFromFile( Path.Combine( _root.FullName, file ), name );
            }
            if ( defect == "duplicate" )
            {
                zip.CreateEntry( "readme.md" );
            }
            if ( defect != "asset" )
            {
                using var binary = zip.CreateEntry( module.Assets.Single() ).Open();
                binary.WriteByte( 1 );
            }
            var metadata = new XElement( "metadata",
                new XElement( "id", module.Id ),
                new XElement( "version", module.Version ),
                new XElement( "license", new XAttribute( "type", "expression" ), defect == "license" ? "MIT" : "AGPL-3.0-only" ),
                new XElement( "readme", "README.md" ),
                new XElement( "repository", new XAttribute( "type", "git" ), new XAttribute( "url", PackageVerifier.RepositoryUrl ),
                    new XAttribute( "commit", defect == "commit" ? "other" : Commit ) ),
                new XElement( "dependencies",
                    new XElement( "group",
                        module.ResolvedDependencies.Select( item =>
                    new XElement( "dependency", new XAttribute( "id", item.Key ),
                        new XAttribute( "version", defect == "dependency" ? item.Value : $"[{item.Value}]" ) ) ) ) ) );
            using var manifest = zip.CreateEntry( module.Id + ".nuspec" ).Open();
            new XElement( "package", metadata ).Save( manifest );
        }
        var hash = PackageVerifier.Hash( path );
        var receipt = new Evidence( module.Fingerprint, hash, Commit, tested );
        File.WriteAllBytes( path + ".json", JsonSerializer.SerializeToUtf8Bytes( receipt, BuildJson.Default.Evidence ) );
        return hash;
    }
}
