using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Xml.Linq;
using Vipl.BookProof.ModuleBuild;
using Xunit;

namespace Vipl.BookProof.Build.Tests;

// #663, #666. Exercise actual NuGet archives, the composition lock and regenerated MSBuild inputs.
public sealed class PackageStoreTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory( "module composition " );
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
        foreach ( var file in PackageVerifier.Documents.Concat( [ "Directory.Build.props", "Directory.Build.targets", "global.json", "BookProof.slnx.DotSettings" ] ) )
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
    // #703. A changed package lock keeps the DLL bytes and source, but cannot reuse an old test receipt.
    // #703, run 2802. A Print payload also contains renderer libraries and notices. All must survive a lock change.
    [ Theory ]
    [ InlineData( false ) ]
    [ InlineData( true ) ]
    public void BindUpdatesOnlyPackageMetadata( bool bundled )
    {
        var consumer = bundled ? _consumer with
        {
            Assets = [ .. _consumer.Assets, "lib/net11.0/Renderer.dll", "notices/Renderer/LICENSE" ]
        } : _consumer;
        PackagePair( consumer: consumer );
        var source = Path.Combine( Directory.CreateDirectory( Path.Combine( _root.FullName, ".bookproof", "semantic-cache" ) ).FullName, "binary.nupkg" );
        File.Copy( Path.Combine( Cache, _consumer.FileName ), source );
        var current = consumer with
        {
            Version = "1.0.0-ci.h5678",
            ResolvedDependencies = new Dictionary<string, string>
            {
                [ _producer.Id ] = "1.0.0-ci.h9999"
            }
        };
        var feed = Directory.CreateDirectory( Path.Combine( Work, "feed" ) ).FullName;
        Assert.Throws<InvalidDataException>( () => _store.Bind( current, Commit, "wrong" ) );
        _store.Bind( current, Commit, PackageVerifier.Hash( source ) );
        var path = Path.Combine( feed, current.FileName );
        Assert.False( File.Exists( path + ".json" ) );
        new PackageVerifier( _root.FullName ).Verify( path, current, Commit );
        using var archive = ZipFile.OpenRead( path );
        foreach ( var ( index, asset ) in current.Assets.Index() )
        {
            using var binary = archive.GetEntry( asset )!.Open();
            Assert.Equal( index + 1, binary.ReadByte() );
            Assert.Equal( - 1, binary.ReadByte() );
        }
    }


    // #663. Build metadata applies to the producer alone even if the solution references an external fork.
    [ Fact ]
    public async Task SdkPacksTheExpectedDocumentsAndLeavesReferencedProjectsAlone()
    {
        var plan = new ModulePlan( [ _producer ], [] );
        ModuleFiles.Write( _root.FullName, Work, plan );
        var property = "-p:BookProofBuildingModule=" + _producer.Id;
        var fork = WriteProject( "external/Fork/Fork.csproj" );
        var producer = WriteProject( _producer.Project );
        Assert.Equal( "Fork", ( await Repository.RunAsync( _root.FullName, 0, "dotnet", "msbuild", fork, "-getProperty:PackageId", property ) ).Trim() );
        Assert.Equal( _producer.Id, ( await Repository.RunAsync( _root.FullName, 0, "dotnet", "msbuild", producer, "-getProperty:PackageId", property ) ).Trim() );
        await Repository.RunAsync( _root.FullName, 0, "dotnet", "pack", producer, "-o", Cache, property,
            "-p:RepositoryType=git", "-p:RepositoryCommit=" + Commit, "-p:IsTrimmable=false", "-p:EnableTrimAnalyzer=false",
            "-p:EnableSingleFileAnalyzer=false", "-p:EnableAotAnalyzer=false" );
        new PackageVerifier( _root.FullName ).Verify( Path.Combine( Cache, _producer.FileName ), _producer, Commit );
    }

    // #664. Evaluate the same consumer through the SDK before and after replacing a candidate.
    // A developer can still select the source project explicitly while the binary lock is present.
    [ Fact ]
    public async Task SourceAndLockedModesResolveExactlyOneProducer()
    {
        var producer = WriteProject( _producer.Project );
        var reference = new XElement( "BookProofModuleReference", new XAttribute( "Include", _producer.Id ),
            new XAttribute( "ProjectPath", _producer.Project ) );
        var consumer = WriteProject( "Consumer.csproj", new XElement( "ItemGroup", reference ) );
        await VerifyAsync( null );
        foreach ( var version in new[] { Version, "1.0.0-ci.h5678" } )
        {
            var candidate = _producer with
            {
                Version = version
            };
            ModuleFiles.Write( _root.FullName, Work, new ModulePlan( [ candidate ], [] ) );
            await VerifyAsync( version );
        }
        await VerifyAsync( null, "-p:BookProofUsePrebuiltModules=false" );
        return;

        bool IsProducer( JsonElement item ) => item.GetProperty( "Identity" ).GetString() == _producer.Id;

        async Task VerifyAsync( string? version, params string[] options )
        {
            var output = await Repository.RunAsync( _root.FullName, 0, "dotnet",
                [ "msbuild", consumer, "-getItem:ProjectReference,PackageReference", .. options ] );
            using var document = JsonDocument.Parse( output );
            var items = document.RootElement.GetProperty( "Items" );
            var projects = items.GetProperty( "ProjectReference" ).EnumerateArray();
            var packages = items.GetProperty( "PackageReference" ).EnumerateArray();
            if ( version is null )
            {
                Assert.Equal( producer, Assert.Single( projects ).GetProperty( "FullPath" ).GetString() );
                Assert.DoesNotContain( packages, IsProducer );
                return;
            }

            Assert.Empty( projects );
            Assert.Equal( $"[{version}]", Assert.Single( packages, IsProducer ).GetProperty( "Version" ).GetString() );
        }
    }

    // #664, #667. A direct project or NuGet reference cannot bypass the generated lock, even in a path with spaces.
    [ Theory ]
    [ InlineData( "ProjectReference", "instead of ProjectReference" ) ]
    [ InlineData( "PackageReference", "Use the locked BookProofModuleReference" ) ]
    public async Task BinaryModeRejectsDirectReferences( string kind, string expected )
    {
        ModuleFiles.Write( _root.FullName, Work, new ModulePlan( [ _producer ], [] ) );
        var item = new XElement( kind, new XAttribute( "Include", kind == "ProjectReference" ? _producer.Project : _producer.Id ) );
        var consumer = WriteProject( "Consumer.csproj", new XElement( "ItemGroup", item ) );
        var output = await Repository.RunAsync( _root.FullName, 1, "dotnet", "msbuild", consumer, "-t:BookProofValidateModuleReferences" );
        Assert.Contains( expected, output );
    }

    // #663. Core of b26df7451 was restored three times out of four from another source that offered its name and version.
    // The tests of a module would then prove foreign bytes. Only the verified feed may supply a module.
    [ Fact ]
    public async Task RestoreTakesModulesFromTheVerifiedFeedOnly()
    {
        var expected = Package( _producer, [], "" );
        ModuleFiles.Write( _root.FullName, Work, new ModulePlan( [ _producer ], [] ) );
        var foreign = Directory.CreateDirectory( Path.Combine( _root.FullName, "foreign" ) ).FullName;
        var archive = Path.Combine( foreign, _producer.FileName );
        File.Copy( Path.Combine( Cache, _producer.FileName ), archive );
        await using ( var zip = await ZipFile.OpenAsync( archive, ZipArchiveMode.Update, TestContext.Current.CancellationToken ) )
        {
            zip.Comment = "foreign";
        }
        new XElement( "configuration", new XElement( "packageSources", new XElement( "clear" ),
            new XElement( "add", new XAttribute( "key", "foreign" ), new XAttribute( "value", foreign ) ) ) ).Save( Path.Combine( _root.FullName, "nuget.config" ) );
        var consumer = WriteProject( "Consumer.csproj", new XElement( "ItemGroup",
            new XElement( "BookProofModuleReference", new XAttribute( "Include", _producer.Id ) ) ) );
        var packages = Path.Combine( _root.FullName, "packages" );
        string[] restore = [ "restore", consumer, "-p:RestorePackagesPath=" + packages, "-p:NuGetAudit=false" ];

        var feed = Directory.CreateDirectory( Path.Combine( Work, "feed" ) ).FullName;
        Assert.Contains( _producer.Id, await Repository.RunAsync( _root.FullName, 1, "dotnet", restore ) );
        File.Copy( Path.Combine( Cache, _producer.FileName ), Path.Combine( feed, _producer.FileName ) );
        await Repository.RunAsync( _root.FullName, 0, "dotnet", restore );
        var name = _producer.FileName.ToLowerInvariant();
        Assert.Equal( expected, PackageVerifier.Hash( Path.Combine( packages, _producer.Id.ToLowerInvariant(), _producer.Version, name ) ) );
    }

    // #663. NuGet takes an unpacked version without asking the verified feed. Each step that offers a package for a restore
    // therefore removes an unpacked one with other bytes, and leaves the same bytes and every other version alone.
    [ Fact ]
    public void OfferedPackagesReplaceOtherBytesThatNuGetHasUnpacked()
    {
        var restored = Path.Combine( _root.FullName, "packages" );
        var store = new PackageStore( _root.FullName, new ModulePlan( [ _producer, _consumer ], [] ), restored );
        PackagePair();
        var stale = Unpack( _producer, "foreign" );
        var same = Unpack( _consumer, null );
        var other = Directory.CreateDirectory( Path.Combine( restored, _producer.Id.ToLowerInvariant(), "1.0.0-ci.h5678" ) );
        store.Materialize();
        Assert.False( Directory.Exists( stale ) );
        Assert.True( Directory.Exists( same ) );
        Assert.True( other.Exists );

        stale = Unpack( _consumer, "foreign" );
        store.Candidate( _consumer, Commit );
        Assert.False( Directory.Exists( stale ) );

        stale = Unpack( _producer, "foreign" );
        Directory.Move( Cache, Path.Combine( _root.FullName, ".bookproof", "module-upstream" ) );
        store.Upstream( _consumer, false );
        Assert.True( Directory.Exists( stale ) );
        store.Upstream( _consumer, true );
        Assert.False( Directory.Exists( stale ) );
        return;

        string Unpack( Module module, string? difference )
        {
            var folder = Directory.CreateDirectory( Path.Combine( restored, module.Id.ToLowerInvariant(), module.Version.ToLowerInvariant() ) ).FullName;
            var archive = Path.Combine( folder, module.FileName.ToLowerInvariant() );
            File.Copy( Path.Combine( Cache, module.FileName ), archive, true );
            if ( difference is not null )
            {
                File.AppendAllText( archive, difference );
            }
            return folder;
        }
    }

    private string WriteProject( string path, XElement? items = null )
    {
        var project = Path.Combine( _root.FullName, path );
        Directory.CreateDirectory( Path.GetDirectoryName( project )! );
        new XElement( "Project", new XAttribute( "Sdk", "Microsoft.NET.Sdk" ),
            new XElement( "PropertyGroup", new XElement( "TargetFramework", "net11.0" ) ), items ).Save( project );
        return project;
    }

    // #670. Core test changes must not schedule binary consumers. Tampering must invalidate both.
    [ Fact ]
    public void SelectionSeparatesTestChangesFromBrokenDependencies()
    {
        PackagePair();
        var edited = _producer with
        {
            Fingerprint = "changed-tests"
        };
        var store = new PackageStore( _root.FullName, new ModulePlan( [ edited, _consumer ], [] ) );
        var selection = store.SelectPackages();
        Assert.Equal( "retest", selection[ edited.Id ] );
        Assert.Equal( "verified", selection[ _consumer.Id ] );
        var ready = Path.Combine( _root.FullName, ".bookproof", "ready" );
        Assert.True( File.Exists( Path.Combine( ready, "candidates", edited.FileName ) ) );
        Assert.False( File.Exists( Path.Combine( ready, edited.FileName ) ) );
        Assert.True( File.Exists( Path.Combine( ready, _consumer.FileName ) ) );
        File.AppendAllText( Path.Combine( Cache, edited.FileName ), "tampered" );
        Assert.Empty( store.SelectPackages() );
    }

    // #666, #670. Run 2138 restored a valid Core archive from another build. Preferences had tested different bytes.
    [ Fact ]
    public void TestOnlyChangesKeepThePackageUsedByConsumers()
    {
        var upstream = PrepareUpstream();
        var candidate = Path.Combine( upstream, "candidates", _producer.FileName );
        Directory.CreateDirectory( Path.GetDirectoryName( candidate )! );
        var original = Path.Combine( upstream, _producer.FileName );
        File.Move( original, candidate );
        File.Move( original + ".json", candidate + ".json" );
        var pinned = PackageVerifier.Hash( candidate );
        var edited = _producer with
        {
            Fingerprint = "revised tests"
        };
        Directory.CreateDirectory( Cache );
        var competing = Package( edited, [], "", "another build" );
        Assert.NotEqual( pinned, competing );
        Assert.False( _store.Cached( edited ) );
        _store.Upstream( edited, true );
        Assert.Equal( Commit, _store.Retest( edited ) );
        Assert.Equal( pinned, _store.Candidate( edited, Commit ) );
        _store.Promote( edited, Commit, pinned );
        Assert.True( _store.Cached( edited ) );
    }

    // #675, #703. In builds 2651 and 2653 retesting an unchanged package dropped its compiler contract.
    [ Theory ]
    [ InlineData( true ) ]
    [ InlineData( false ) ]
    public void RetestKeepsOnlyTheMatchingReferenceProof( bool matches )
    {
        var implementation = Convert.ToHexStringLower( SHA256.HashData( [ 1 ] ) );
        var proof = new ReferenceProof( "Library.dll", matches ? implementation : new string( '0', 64 ), new string( 'c', 64 ) );
        var hash = Package( _producer, [], "", reference: proof );
        var edited = _producer with
        {
            Fingerprint = "changed tests"
        };
        _store.Upstream( edited, true );
        Assert.Equal( Commit, _store.Retest( edited ) );
        _store.Promote( edited, Commit, hash );
        var bytes = File.ReadAllBytes( Path.Combine( Cache, edited.FileName + ".json" ) );
        var receipt = JsonSerializer.Deserialize( bytes, BuildJson.Default.Evidence );
        Assert.NotNull( receipt );
        Assert.Equal( edited.Fingerprint, receipt.Fingerprint );
        Assert.Equal( matches ? proof : null, receipt.Reference );
    }

    private string PrepareUpstream()
    {
        PackagePair();
        var upstream = Path.Combine( _root.FullName, ".bookproof", "module-upstream" );
        Directory.Move( Cache, upstream );
        return upstream;
    }

    // #670. A previous run proves only the binary when private test sources change.
    [ Fact ]
    public void RetestRequiresTheSameBinaryAndUnchangedPackageBytes()
    {
        var upstream = PrepareUpstream();
        _store.Upstream( _consumer, true );
        var feed = Path.Combine( Work, "feed", _consumer.FileName );
        File.Copy( Path.Combine( upstream, _consumer.FileName ), feed );
        var hash = _store.Candidate( _consumer, Commit );
        _store.Promote( _consumer, Commit, hash );
        File.Delete( feed );
        var edited = _consumer with
        {
            Fingerprint = "new-tests"
        };
        Assert.False( _store.Cached( edited ) );
        Assert.Null( _store.Retest( edited with
        {
            Binary = new string( 'b', 64 )
        } ) );
        Assert.False( File.Exists( feed ) );
        Assert.Equal( Commit, _store.Retest( edited ) );
        Assert.Equal( hash, _store.Candidate( edited, Commit ) );
        Assert.False( _store.Cached( edited ) );
        _store.Promote( edited, Commit, hash );
        Assert.True( _store.Cached( edited ) );
        File.AppendAllText( Path.Combine( Cache, _consumer.FileName ), "tampered" );
        Assert.Null( _store.Retest( edited ) );
    }

    // #666. A cache hit is valid only for the package actually tested against the current upstream bytes.
    [ Fact ]
    public void PromotionRequiresUnchangedCandidateAndUpstream()
    {
        var upstream = PrepareUpstream();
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
        new( "BookProof.Module." + name,
            Version,
            name,
            $"src/{name}/Library.csproj",
            [ "lib/net11.0/Library.dll" ],
            [ new TestProject( $"tests/{name}/Tests.csproj" ) ],
            dependencies,
            new string( 'a', 64 ) );

    private void PackagePair( string defect = "", Module? consumer = null )
    {
        var hash = Package( _producer, [], "" );
        Package( consumer ?? _consumer, new Dictionary<string, string>
        {
            [ _producer.Id ] = defect == "tested" ? "other" : hash
        }, defect );
    }

    private string Package( Module module, Dictionary<string, string> tested, string defect, string comment = "", ReferenceProof? reference = null )
    {
        var path = Path.Combine( Cache, module.FileName );
        using ( var zip = ZipFile.Open( path, ZipArchiveMode.Create ) )
        {
            zip.Comment = comment;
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
                foreach ( var ( index, asset ) in module.Assets.Index() )
                {
                    using var binary = zip.CreateEntry( asset ).Open();
                    binary.WriteByte( checked( ( byte ) ( index + 1 ) ) );
                }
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
        var receipt = new Evidence( module.Fingerprint, hash, Commit, tested, module.Binary, reference );
        File.WriteAllBytes( path + ".json", JsonSerializer.SerializeToUtf8Bytes( receipt, BuildJson.Default.Evidence ) );
        return hash;
    }
}
