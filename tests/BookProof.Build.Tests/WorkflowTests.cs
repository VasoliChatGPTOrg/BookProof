using System.Globalization;
using System.Xml.Linq;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;
using YamlDotNet.RepresentationModel;

namespace Vipl.BookProof.Build.Tests;

public sealed partial class WorkflowTests
{
    private const string Gui = "dotnet test tests/BookProof.App.Tests ";
    private static readonly YamlNode Workflow = Load();
    private static readonly Dictionary<string, YamlNode> Jobs = ( ( YamlMappingNode ) Workflow[ "jobs" ] ).Children
        .ToDictionary( pair => pair.Key.ToString(), pair => pair.Value );

    private static void AssertOptIn( YamlNode input )
    {
        Assert.Equal( "boolean", Field( input, "type" ) );
        Assert.Equal( "false", Field( input, "default" ) );
    }

    private static YamlNode Load( string name = "build.yml" ) => ReadYaml( Path.Combine( Repository.Root, ".github", "workflows", name ) );

    private static YamlNode ReadYaml( string path )
    {
        using var reader = File.OpenText( path );
        var stream = new YamlStream();
        stream.Load( reader );
        return stream.Documents.Single().RootNode;
    }

    private static string? Field( YamlNode node, string key ) =>
        ( ( YamlMappingNode ) node ).Children.TryGetValue( key, out var value ) ? value.ToString() : null;

    private static IEnumerable<YamlNode> Steps( YamlNode job ) =>
        ( ( YamlSequenceNode ) job[ "steps" ] ).Children;

    // #521 and #667. Catalog parity crosses packages. It needs the generator without a second Core test suite.
    [ Fact ]
    public void CatalogIntegrationRunsWithTheSharedHostOnBothPlatforms()
    {
        var project = XDocument.Load( Path.Combine( Repository.Root, "tests", "BookProof.Tests", "BookProof.Tests.csproj" ) );
        Assert.Empty( project.Descendants( "BookProofModuleReference" ) );
        Assert.EndsWith( "/BookProof.Catalogs.csproj", ( string? ) Assert.Single( project.Descendants( "ProjectReference" ) ).Attribute( "Include" ) );
        Assert.EndsWith( "/test-host/Tests.props", ( string? ) Assert.Single( project.Descendants( "Import" ) ).Attribute( "Project" ) );
        foreach ( var job in new[] { "linux-checks", "macos-checks" } )
        {
            Assert.Contains( Steps( Jobs[ job ] ), step => Field( step, "uses" ) == "./.github/actions/integration-tests"
                && Field( step[ "with" ], "project" ) == "BookProof.Tests" );
        }
    }

    // #675. Unassigned macOS jobs expired in runs 2429 (44 slots) and 2467 (five slots).
    [ Fact ]
    public void NativeChecksBoundConcurrencyWithoutDroppingModules()
    {
        // #665. Missing or failed native plans must block the quality gate.
        var plan = Jobs[ "native-plan" ];
        // #675. Run 2473 exhausted hosted ARM64 capacity even with three slots. Keep both architectures covered.
        Assert.Equal( "macos-15-intel", Field( plan, "runs-on" ) );
        Assert.Equal( "macos-15", Field( Jobs[ "macos-checks" ], "runs-on" ) );
        Assert.Equal( "macos-15-intel", Field( Jobs[ "gui-macos" ], "runs-on" ) );
        var select = Assert.Single( Steps( plan ), step => Field( step, "id" ) == "select" );
        Assert.Equal( Field( Jobs[ "module-macos" ], "runs-on" ), Field( plan, "runs-on" ) );
        Assert.Equal( "${{ needs.prepare.outputs.macos_module_matrix }}", Field( select[ "env" ], "SUITES" ) );
        Assert.Contains( "!inputs.rebuild_modules", Field( select[ "env" ], "REUSE" ) );
        Assert.Contains( "needs.native-plan.outputs.pending == 'true'", Field( Jobs[ "module-macos" ], "if" ) );
        var gate = Commands( Jobs[ "prebuild-quality" ] );
        Assert.Contains( "true/success/true) test \"$NATIVE_RESULT\" = success", gate );
        Assert.Contains( "true/success/false|false/skipped/) test \"$NATIVE_RESULT\" = skipped", gate );
        Assert.Contains( "*) exit 1", gate );
        var strategy = Jobs[ "module-macos" ][ "strategy" ];
        Assert.Equal( "3", Field( strategy, "max-parallel" ) );
        Assert.Equal( "false", Field( strategy, "fail-fast" ) );
        Assert.Equal( "${{ fromJSON(needs.native-plan.outputs.matrix) }}", Field( strategy[ "matrix" ], "include" ) );
    }

    private static IEnumerable<YamlNode> NativeSteps() =>
        Steps( ReadYaml( Path.Combine( Repository.Root, ".github", "actions", "native-suite", "action.yml" ) )[ "runs" ] );

    // #675, #667. Only a native cache miss needs external fixtures and a fresh execution against the locked package.
    [ Fact ]
    public void NativeChecksUseTheRegisteredTestHost()
    {
        var job = Steps( Jobs[ "module-macos" ] ).ToList();
        var steps = NativeSteps().ToList();
        var restore = Assert.Single( job, step => Field( step, "uses" ) == RestoreComposition );
        Assert.Equal( "packages", Field( restore, "id" ) );
        var calls = job.Where( step => Field( step, "uses" ) == "./.github/actions/native-suite" ).ToArray();
        Assert.Equal( 4, calls.Length );
        for ( var index = 0; index < calls.Length; index ++ )
        {
            var call = calls[ index ];
            Assert.True( job.IndexOf( restore ) < job.IndexOf( call ) );
            Assert.Contains( "!cancelled() && steps.packages.outcome == 'success'", Field( call, "if" ) );
            Assert.Contains( $"matrix.suites[{index}].module != ''", Field( call, "if" ) );
            Assert.Contains( $"toJSON(matrix.suites[{index}])", Field( call[ "with" ], "suite" ) );
            Assert.Equal( "${{ !inputs.rebuild_modules }}", Field( call[ "with" ], "reuse" ) );
        }
        var native = Assert.Single( steps, step => Field( step, "id" ) == "native" );
        var evidence = Assert.Single( steps, step => Field( step, "id" ) == "evidence" );
        Assert.True( steps.IndexOf( native ) < steps.IndexOf( evidence ) );
        Assert.Contains( "nativeReceipt(await nativeEnvironment(exec), JSON.parse(process.env.SUITE), modules)", Field( native[ "with" ], "script" ) );
        Assert.Contains( "steps.native.outputs.key", Field( evidence[ "with" ], "key" ) );
        var checkout = Assert.Single( job, step => Field( step, "uses" )?.StartsWith( "actions/checkout@", StringComparison.Ordinal ) == true );
        Assert.Null( Field( checkout[ "with" ], "submodules" ) );
        var inputs = Assert.Single( steps, step => Field( step, "id" ) == "native-inputs" );
        var tests = Assert.Single( steps, step => Field( step, "name" ) == "Test the exact module package" );
        Assert.True( steps.IndexOf( inputs ) < steps.IndexOf( tests ) );
        Assert.All( new[] { inputs, tests }, step => Assert.Equal( "steps.evidence.outputs.cache-hit != 'true'", Field( step, "if" ) ) );
        Assert.Equal( "${{ toJSON(fromJSON(inputs.suite).submodules) }}", Field( inputs[ "env" ], "MODULE_SUBMODULES" ) );
        Assert.Contains( "exec.exec('git', ['submodule', 'update'", Field( inputs[ "with" ], "script" ) );
        Assert.Contains( "suite?.kind !== 'test'", Field( inputs[ "with" ], "script" ) );
        Assert.Contains( "dotnet test \"$TEST_PROJECT\" -c Release", Field( tests, "run" ) );
        Assert.DoesNotContain( "dotnet run", Field( tests, "run" ) );
        var results = Assert.Single( steps, step => Field( step, "name" ) == "Retain native test results" );
        Assert.Contains( "!cancelled()", Field( results, "if" ) );
        Assert.Contains( "steps.native-inputs.outcome == 'success'", Field( results, "if" ) );
        Assert.Equal( "error", Field( results[ "with" ], "if-no-files-found" ) );
    }

    // #666. The verifier uses the pinned SDK before a consumer can import package references.
    [ Fact ]
    public void ConsumersInstallTheSdkBeforeVerifyingPackages()
    {
        var consumers = Jobs.Values
            .Where( job => Field( job, "uses" ) is null )
            .Select( job => Steps( job ).ToList() )
            .Where( steps => steps.Any( step => Field( step, "uses" ) == RestoreComposition ) )
            .ToArray();
        Assert.True( consumers.Length >= 12 );
        foreach ( var steps in consumers )
        {
            var sdk = steps.FindIndex( step => Field( step, "uses" )?.StartsWith( "actions/setup-dotnet@", StringComparison.Ordinal ) == true );
            Assert.True( sdk >= 0 && sdk < steps.FindIndex( step => Field( step, "uses" ) == RestoreComposition ) );
        }
    }

    // MOD-23, #666. A prepared plan alone cannot prove that the package tests ran.
    [ Fact ]
    public void OnlyVerifiedCompositionReportsPackageProvenance()
    {
        Assert.Contains( Steps( Jobs[ "prepare" ] ), step => Field( step, "uses" ) == "actions/github-script@v9"
            && Field( step[ "with" ], "script" )?.Contains( "verification-summary/ownership.cjs" ) == true );
        var steps = Steps( Jobs[ "module-builds" ] ).ToList();
        var verify = steps.FindIndex( step => Field( step, "run" )?.Contains( "tools/BookProof.ModuleBuild -c Release -- lock" ) == true );
        var report = Assert.Single( steps, step => Field( step, "uses" ) == "actions/github-script@v9"
            && Field( step[ "with" ], "script" )?.Contains( "verification-summary/packages.cjs" ) == true );
        Assert.True( verify >= 0 && steps.IndexOf( report ) > verify );
        Assert.Null( Field( report, "if" ) );
        Assert.Contains( "composition.lock.json", Field( report[ "with" ], "script" ) );
    }

    // #666. A failed wave may only trigger read-only artifact selection before the next module matrix.
    private static void AssertModuleRecovery( YamlNode job )
    {
        Assert.Contains( "contains(needs.*.result, 'failure')", Field( job, "if" ) );
        var permissions = ( YamlMappingNode ) job[ "permissions" ];
        Assert.Equal( "read", Field( permissions, "actions" ) );
        Assert.All( permissions.Children.Values, value => Assert.Equal( "read", value.ToString() ) );
        Assert.Collection( Steps( job ),
            checkout => Assert.Equal( "actions/checkout@v7", Field( checkout, "uses" ) ),
            select =>
            {
                Assert.Equal( "actions/github-script@v9", Field( select, "uses" ) );
                Assert.Equal( "await require('./scripts/module-matrix.cjs').recover({github, context, core}, JSON.parse(process.env.WAVE))",
                    Field( select[ "with" ], "script" ) );
            } );
    }

    // MOD-23, #666. The owner requires every main push to reach application packaging after verification.
    [ Fact ]
    public void MainPushAndExplicitDispatchEnableIntegration()
    {
        var input = Workflow[ "on" ][ "workflow_dispatch" ][ "inputs" ][ "run_integration" ];
        Assert.Equal( "boolean", Field( input, "type" ) );
        Assert.Equal( "true", Field( input, "default" ) );
        Assert.False( string.IsNullOrWhiteSpace( Field( input, "description" ) ) );
        Assert.All( Steps( Jobs[ "module-builds" ] ), step => Assert.Null( Field( step, "continue-on-error" ) ) );
        Assert.Null( Field( Jobs[ "module-builds" ], "continue-on-error" ) );

        var recovery = Jobs.Where( job => job.Key.StartsWith( "independent-", StringComparison.Ordinal ) ).ToDictionary();
        Assert.NotEmpty( recovery );
        Assert.All( recovery.Values, AssertModuleRecovery );
        var remaining = Jobs.Where( job => !recovery.ContainsKey( job.Key ) && job.Key is not ( "prepare" or "module-builds" or "cleanup-review" )
                && Field( job.Value, "uses" ) != "./.github/workflows/module.yml" )
            .ToDictionary( job => job.Key, job => Field( job.Value, "if" ) ?? "" );
        var gated = new HashSet<string>();
        while ( remaining.Count > 0 )
        {
            var ready = remaining
                .Where( job => job.Value.Contains( "(inputs.run_integration || (github.event_name == 'push' && github.ref == 'refs/heads/main')) && " )
                || gated.Any( parent => job.Value.Split( " && (", 2 )[ 0 ].Contains( $"needs.{parent}.result == 'success'" ) ) )
                .Select( job => job.Key )
                .ToArray();
            Assert.True( ready.Length > 0, string.Join( ", ", remaining.Keys ) );
            foreach ( var name in ready )
            {
                remaining.Remove( name );
                gated.Add( name );
            }
        }
    }

    // #675. Package failures must not hide repository checks, which run once and participate in the Linux result.
    [ Fact ]
    public void SourceChecksOnlyDependOnPreparation()
    {
        var source = Jobs[ "source-checks" ];
        Assert.Equal( "prepare", Field( source, "needs" ) );
        Assert.Contains( "(inputs.run_integration || (github.event_name == 'push' && github.ref == 'refs/heads/main')) && !inputs.full_cleanup_review && !cancelled()", Field( source, "if" ) );
        Assert.Contains( "needs.prepare.result == 'success'", Field( source, "if" ) );
        Assert.Null( Field( source, "continue-on-error" ) );
        Assert.All( Steps( source ), step => Assert.Null( Field( step, "continue-on-error" ) ) );
        Assert.Contains( Steps( source ), step => Field( step, "uses" )?.StartsWith( "actions/setup-dotnet@", StringComparison.Ordinal ) == true );
        Assert.DoesNotContain( Steps( source ), step => Field( step, "uses" ) == "./.github/actions/restore-module-composition" );
        var checkout = Assert.Single( Steps( source ), step => Field( step, "uses" )?.StartsWith( "actions/checkout@", StringComparison.Ordinal ) == true );
        Assert.Equal( "true", Field( checkout[ "with" ], "submodules" ) );
    }

    // #675 and #667. Keep repository policy checks independent of package reuse.
    [ Theory ]
    [ InlineData( "dotnet run --project tools/BookProof.CodeMetrics -c Release -- clones" ) ]
    [ InlineData( "dotnet test tests/BookProof.Build.Tests" ) ]
    public void PolicyRunsOnceEvenAfterFailure( string command )
    {
        var steps = Jobs.Values.Where( job => Field( job, "uses" ) is null ).SelectMany( Steps );
        var match = Assert.Single( steps, step => Field( step, "run" )?.Contains( command ) == true );
        Assert.Contains( match, Steps( Jobs[ "source-checks" ] ) );
        Assert.Equal( "${{ !cancelled() }}", Field( match, "if" ) );
    }

    // #516, #675. The policy runner has no desktop assets. Check the actual restored graph once on Linux.
    [ Fact ]
    public void DesktopNativeVersionsUseTheIntegratedRestore()
    {
        var test = $"{typeof( ProjectPolicyTests ).FullName}.{nameof( ProjectPolicyTests.NativeReleasesMatchTheDesktopRestore )}";
        Assert.Contains( Steps( Jobs[ "source-checks" ] ), step => Field( step, "run" )?.Contains( $"FullyQualifiedName!={test}" ) == true );
        var steps = Steps( Jobs[ "linux-checks" ] ).ToList();
        var check = Assert.Single( steps, step => Field( step, "uses" ) == "./.github/actions/integration-tests"
            && Field( step[ "with" ], "project" ) == "BookProof.Build.Tests" );
        Assert.Equal( test, Field( check[ "with" ], "test" ) );
        Assert.Contains( "steps.build.outcome == 'success'", Field( check, "if" ) );
        Assert.Null( Field( check, "continue-on-error" ) );
        Assert.Contains( steps.TakeWhile( step => step != check ), step => Field( step, "id" ) == "build" );
    }

    // #676. Only the GUI jobs run the GUI suite, each as one numbered part of it.
    // #667. The parts of a job name every class of checks exactly once, so a run leaves none out and repeats none.
    [ Fact ]
    public void OnlyGuiJobsRunTheSuiteAndTheirPartsNameEveryClassOnce()
    {
        var classes = Directory.EnumerateFiles( Path.Combine( Repository.Root, "tests/BookProof.App.Tests" ), "*.cs" )
            .SelectMany( path => SyntaxFactory.ParseCompilationUnit( File.ReadAllText( path ) ).DescendantNodes().OfType<AttributeSyntax>() )
            .Where( attribute => attribute.Name.ToString() is "AvaloniaFact" or "AvaloniaTheory" or "Fact" or "Theory" )
            .Select( attribute => attribute.Ancestors().OfType<ClassDeclarationSyntax>().First().Identifier.Text )
            .Distinct()
            .Order( StringComparer.Ordinal )
            .ToArray();
        Assert.NotEmpty( classes );

        foreach ( var ( name, job ) in Jobs.Where( pair => Field( pair.Value, "uses" ) is null ) )
        {
            var runs = Steps( job ).Select( step => Field( step, "run" ) ).Where( run => run?.Contains( Gui, StringComparison.Ordinal ) == true ).ToArray();
            if ( name is not ( "gui-linux" or "gui-macos" or "gui-windows" ) )
            {
                Assert.Empty( runs );
                continue;
            }
            // #764. The Windows subset has no optional corpus or hardware tests.
            var skipPolicy = name == "gui-linux" ? "" : "${{ matrix.os == 'windows' && 'xUnit.FailSkips=true' || '' }} ";
            Assert.EndsWith( " --filter \"${{ matrix.checks }}\" -- " + skipPolicy + "RunConfiguration.TreatNoTestsAsError=true", Assert.Single( runs ), StringComparison.Ordinal );
            Assert.Contains( Steps( job ), step => Field( step, "uses" ) == "actions/upload-artifact@v7" && Field( step[ "with" ], "path" ) == "artifacts/gui-tests/*.trx" );
            var strategy = job[ "strategy" ];
            Assert.Equal( "false", Field( strategy, "fail-fast" ) );
            var parts = ( ( YamlSequenceNode ) strategy[ "matrix" ][ "include" ] ).Children;
            // #764. A focused Windows run supplements the two complete suites.
            if ( name == "gui-windows" )
            {
                Assert.Equal( "windows-latest", Field( job, "runs-on" ) );
                var part = Assert.Single( parts );
                Assert.Equal( "windows", Field( part, "os" ) );
                Assert.Equal( "1", Field( part, "shard" ) );
                Assert.Equal( "Category=WindowsAcceptance", Field( part, "checks" ) );
                Assert.Equal( "${{ github.workspace }}/artifacts/windows-captures", Field( job[ "env" ], "BOOKPROOF_CAPTURE_DIR" ) );
                var pictures = Assert.Single( Steps( job ), step => Field( step, "name" ) == "Retain Windows interaction evidence" );
                Assert.Equal( "${{ !cancelled() && matrix.os == 'windows' }}", Field( pictures, "if" ) );
                Assert.Equal( "artifacts/windows-captures/win19-*.png", Field( pictures[ "with" ], "path" ) );
                Assert.Equal( "error", Field( pictures[ "with" ], "if-no-files-found" ) );
                continue;
            }
            var numbers = Enumerable.Range( 1, parts.Count ).Select( i => i.ToString( CultureInfo.InvariantCulture ) );
            Assert.Equal( numbers, parts.Select( part => Field( part, "shard" ) ) );
            // The filter ignores case, so a bare ReviewChecks would also select a method such as PrintPreviewChecks.
            Assert.Equal( classes.Select( type => $".{type}." ),
                parts.SelectMany( part => Field( part, "checks" )!.Split( '|' ) ).Order( StringComparer.Ordinal ) );
        }
    }

    // #675, #676. GitHub resolves the YAML alias to the same required-success gate for both OS aggregates.
    [ Theory ]
    [ InlineData( "test", "linux-checks", "gui-linux", "source-checks" ) ]
    [ InlineData( "test-macos", "macos-checks", "gui-macos" ) ]
    [ InlineData( "integration-tests", "test", "test-macos", "gui-windows" ) ]
    public void AggregatesRequireAllJobs( string name, params string[] dependencies )
    {
        var job = Jobs[ name ];
        AssertDependencies( name, dependencies );
        Assert.Equal( "${{ (inputs.run_integration || (github.event_name == 'push' && github.ref == 'refs/heads/main')) && !inputs.full_cleanup_review && !cancelled() }}", Field( job, "if" ) );
        var gate = Assert.Single( Steps( job ) );
        Assert.Equal( "${{ toJSON(needs) }}", Field( gate[ "env" ], "RESULTS" ) );
        Assert.Contains( "v[\"result\"] != \"success\"", Field( gate[ "with" ], "script" ) );
        Assert.Contains( "core.setFailed", Field( gate[ "with" ], "script" ) );
        if ( name == "test" )
        {
            Assert.Equal( "${{ needs.linux-checks.outputs.compiled }}", Field( job[ "outputs" ], "compiled" ) );
        }
    }
}
