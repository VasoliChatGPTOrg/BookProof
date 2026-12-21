using System.Reflection;
using System.Text.Json;
using System.Xml.Linq;
using Xunit;

namespace Vipl.BookProof.Architecture.Tests;

public sealed class BoundaryTests
{
    private static readonly string Root = typeof( BoundaryTests ).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single( item => item.Key == "RepositoryRoot" ).Value!;
    private static readonly JsonElement Registry = JsonElement.Parse( File.ReadAllBytes( Path.Combine( Root, "build", "modules.json" ) ) );
    private static readonly ModuleGraph Graph = new( Root, Registry );

    public static TheoryData<string> Owners => [ .. Graph.Owners ];

    // MOD-31, #675. Include fixtures, editions and contract projects in each owner's exact dependency set.
    [ Theory ]
    [ MemberData( nameof( Owners ) ) ]
    public void ProjectsMatchRegistry( string owner ) => Graph.Verify( owner );

    // #667. Packages and contracts must invalidate their evidence when the shared test host changes.
    [ Fact ]
    public void AllModuleSuitesUseTheSharedHost()
    {
        var host = Path.GetFullPath( Path.Combine( Root, "build", "test-host", "Tests.props" ) );
        var modules = Registry.GetProperty( "modules" ).EnumerateArray();
        var contracts = Registry.GetProperty( "contracts" ).EnumerateArray();
        Assert.NotEmpty( contracts );
        foreach ( var module in modules.Concat( contracts ) )
        {
            Assert.Contains( module.GetProperty( "inputs" ).EnumerateArray(), input => input.GetString() == "build/test-host" );
            JsonElement[] suites = module.TryGetProperty( "tests", out var tests ) ? [ .. tests.EnumerateArray() ] : [ module ];
            Assert.NotEmpty( suites );
            foreach ( var suite in suites )
            {
                Assert.Equal( "test", suite.GetProperty( "kind" ).GetString() );
                var project = Path.GetFullPath( suite.GetProperty( "project" ).GetString()!, Path.GetFullPath( Root ) );
                var imports = XDocument.Load( project ).Descendants( "Import" ).Attributes( "Project" );
                Assert.Contains( imports, item => Path.GetFullPath( item.Value, Path.GetDirectoryName( project )! ) == host );
            }
        }
    }

    // #647. The shell consumes shared contracts and primitives. Feature selection belongs to the host.
    [ Fact ]
    public void ShellDoesNotChooseFeatures()
    {
        var dependencies = Registry.GetProperty( "modules" ).EnumerateArray().ToDictionary(
            entry => entry.GetProperty( "id" ).GetString()!,
            entry => entry.TryGetProperty( "dependencies", out var items )
                ? items.EnumerateArray().Select( item => item.GetString()! ).ToArray()
                : [] );
        Assert.Empty( ForbiddenShellDependencies( dependencies ) );
    }

    // #675. Projection can support Projects indirectly, but cannot be selected by Shell.
    [ Fact ]
    public void ShellRejectsDirectModelAccessAndFeaturesBehindAllowedDependencies()
    {
        var dependencies = new Dictionary<string, string[]>
        {
            [ "BookProof.Module.Shell" ] = [ "BookProof.Module.Projects", "BookProof.Module.SourceModel" ],
            [ "BookProof.Module.Projects" ] = [ "BookProof.Module.Projection" ],
            [ "BookProof.Module.Projection" ] = [ "BookProof.Module.Print" ],
            [ "BookProof.Module.SourceModel" ] = [],
            [ "BookProof.Module.Print" ] = []
        };
        Assert.Equal( [ "BookProof.Module.Print", "BookProof.Module.SourceModel" ], ForbiddenShellDependencies( dependencies ).Order( StringComparer.Ordinal ) );
    }

    private static IEnumerable<string> ForbiddenShellDependencies( Dictionary<string, string[]> dependencies )
    {
        string[] allowed = [ "Core", "Composition", "UI", "Ribbon.Contracts", "Ribbon.Session", "Preferences", "Generators", "PortableStorage",
            "BookModel", "Markup", "Projects", "Validation", "WorkspaceModel" ];
        var permitted = allowed.Select( name => "BookProof.Module." + name ).ToHashSet();
        var direct = dependencies[ "BookProof.Module.Shell" ];
        var pending = new Stack<string>( direct );
        var visited = new HashSet<string>();
        while ( pending.TryPop( out var module ) )
        {
            if ( !visited.Add( module ) )
                continue;
            foreach ( var dependency in dependencies[ module ] )
            {
                pending.Push( dependency );
            }
        }
        return direct.Except( permitted ).Union( visited.Except( permitted ).Except( [ "BookProof.Module.Projection", "BookProof.Module.SourceModel" ] ) );
    }

    // #650, #645 and #675. A registered dependency cannot authorize runtime feature imports in a foundation.
    [ Theory ]
    [ InlineData( "BookProof.Module.Core" ) ]
    [ InlineData( "BookProof.Module.Composition" ) ]
    public void FoundationsAcceptOnlyAnalyzerTools( string owner )
    {
        ModuleGraph.CheckFoundation( owner, XElement.Parse( """<BookProofModuleReference Include="BookProof.Module.Generators" OutputItemType="Analyzer" ReferenceOutputAssembly="false" />""" ) );
        string[] invalid =
        [
            """<BookProofModuleReference Include="BookProof.Module.Reading" />""",
            """<BookProofModuleReference Include="BookProof.Module.Generators" />""",
            """<PackageReference Include="BookProof.Module.Print" />"""
        ];
        foreach ( var item in invalid )
        {
            var error = Assert.Throws<InvalidDataException>( () => ModuleGraph.CheckFoundation( owner, XElement.Parse( item ) ) );
            Assert.Contains( owner, error.Message );
        }
    }

    // #664, #667 and #675. Reject bypasses, mismatched targets, hidden fixture inputs and stale graph edges.
    [ Fact ]
    public void RejectsUntrackedOrUnnecessaryInputs()
    {
        var directory = Directory.CreateTempSubdirectory( "bookproof-graph-" );
        try
        {
            var project = directory.CreateSubdirectory( "src/A" );
            var tests = directory.CreateSubdirectory( "tests/A" );
            File.WriteAllText( Path.Combine( project.FullName, "A.csproj" ), "<Project />" );
            const string target = """<BookProofModuleReference Include="BookProof.Module.A" ProjectPath="../../src/A/A.csproj" />""";
            Verify( target );
            Reject( """<ProjectReference Include="../../src/A/A.csproj" />""", "bypasses" );
            Reject( target.Replace( "/A/A.csproj", "/B/B.csproj" ), "targets differ" );
            Reject( target + """<ProjectReference Include="../Fixtures/Fixtures.csproj" />""", "untracked fixture" );
            // #667. A copied book must invalidate the package test cache when its bytes change.
            Reject( target + """<None Include="../../samples/revision.epub" />""", "untracked sample" );
            Reject( target + """<Import Project="../../build/test-host/Tests.props" />""", "missing test host" );
            Reject( "", "tests must reference" );
            Reject( target, "unused dependencies", "\"BookProof.Module.UI\"" );

            void Reject( string body, string message, string dependencies = "" ) =>
                Assert.Contains( message, Assert.Throws<InvalidDataException>( () => Verify( body, dependencies ) ).Message );

            void Verify( string body, string dependencies = "" )
            {
                File.WriteAllText( Path.Combine( tests.FullName, "A.csproj" ), $"<Project>{body}</Project>" );
                var registry = JsonElement.Parse( $$"""
                    {"modules":[{"id":"BookProof.Module.A","project":"src/A/A.csproj","dependencies":[{{dependencies}}],
                    "tests":[{"project":"tests/A/A.csproj"}]}]}
                    """ );
                new ModuleGraph( directory.FullName, registry ).Verify( "BookProof.Module.A" );
            }
        }
        finally
        {
            directory.Delete( true );
        }
    }
}
