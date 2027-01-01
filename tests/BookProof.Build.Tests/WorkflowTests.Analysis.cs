using Xunit;
using YamlDotNet.RepresentationModel;

namespace Vipl.BookProof.Build.Tests;

public sealed partial class WorkflowTests
{
    // #670 and #675. BookProof.slnx omits the three platform heads and the SingleView test project and its host.
    [ Fact ]
    public void PeriodicCodeQlTracesEveryPlatformFromSource()
    {
        var job = Load( "code-quality-review.yml" )[ "jobs" ][ "global-codeql" ];
        var strategy = job[ "strategy" ];
        Assert.Equal( "false", Field( strategy, "fail-fast" ) );
        var targets = ( ( YamlSequenceNode ) strategy[ "matrix" ][ "include" ] ).Children;
        var workloads = targets.ToDictionary( target => Field( target, "project" )!, target => Field( target, "workload" ) );
        Assert.Null( workloads[ "BookProof.slnx" ] );
        Assert.Null( workloads[ "tests/BookProof.SingleView.Tests" ] );
        Assert.Equal( "wasm-tools", workloads[ "src/BookProof.Browser" ] );
        Assert.Equal( "android", workloads[ "src/BookProof.Android" ] );
        Assert.Equal( "ios", workloads[ "src/BookProof.iOS" ] );
        Assert.Distinct( targets.Select( target => Field( target, "category" ) ) );
        foreach ( var key in new[] { "BOOKPROOF_WORKLOAD_VERSION", "BOOKPROOF_XCODE" } )
        {
            Assert.Equal( Field( Workflow[ "env" ], key ), Field( job[ "env" ], key ) );
        }
        Assert.Contains( "dotnet build \"$PROJECT\"", Commands( job ) );
        Assert.Contains( "iossimulator-arm64", Commands( job ) );
        Assert.DoesNotContain( Steps( job ), step => Field( step, "uses" ) == RestoreComposition );
        var analyze = Assert.Single( Steps( job ), step => Field( step, "uses" ) == "github/codeql-action/analyze@v4" );
        Assert.Equal( "${{ matrix.category }}", Field( analyze[ "with" ], "category" ) );
    }

    // #675. Run 51447963425 linked two HarfBuzz archives during the C# scan. Keep the native link in publish.
    [ Fact ]
    public void BrowserSourceScanCompilesManagedCodeAndIntegrationRunsTheLinkedSite()
    {
        var trace = Commands( Load( "code-quality-review.yml" )[ "jobs" ][ "global-codeql" ] );
        Assert.Contains( "src/BookProof.Browser", trace );
        Assert.Contains( "dotnet build \"$PROJECT\" -c Release -m:1 -t:Compile", trace );
        Assert.Contains( "test -s \"$PROJECT/obj/Release/net11.0-browser/BookProof.Browser.dll\"", trace );
        var browser = Commands( Jobs[ "browser" ] );
        Assert.Contains( "dotnet publish src/BookProof.Browser", browser );
        Assert.Contains( "node tests/browser/smoke.mjs", browser );
    }

    // #666 and #673. Pushes displaced pending rehearsals 2107, 2109, 2113, 2115 and 2117.
    // #703. The monthly dispatch can arrive while the second half of a comparison is pending (2914 and 2915).
    [ Fact ]
    public void VerificationQueueSurvivesPushesAndMonthlyRunsWithoutReplacingTheBranchBaseline()
    {
        Assert.Contains( "inputs.run_integration && inputs.verify_only && !inputs.full_cleanup_review && ' [verify-only]'", Field( Workflow, "run-name" ) );
        var concurrency = Workflow[ "concurrency" ];
        Assert.Equal( "${{ inputs.run_integration && inputs.verify_only && !inputs.full_cleanup_review && (github.actor == 'github-actions[bot]' && 'scheduled-verification-' || 'verification-') || '' }}${{ github.workflow }}-${{ github.ref }}", Field( concurrency, "group" ) );
        Assert.Equal( "false", Field( concurrency, "cancel-in-progress" ) );
        var saves = Steps( Jobs[ "module-builds" ] ).Where( step => Field( step, "uses" ) == "actions/cache/save@v5"
            && Field( step, "id" ) != "parity-batch" ).ToArray();
        Assert.Equal( 2, saves.Length );
        Assert.All( saves, step => Assert.Contains( "!inputs.verify_only", Field( step, "if" ) ) );
    }

    // #703. A normal batch can contain older producer commits even when all inputs still match.
    [ Fact ]
    public void ColdRehearsalSharesLockedArchivesOnlyWithTheSameVerificationRevision()
    {
        var steps = Steps( Jobs[ "module-builds" ] ).ToArray();
        var save = Assert.Single( steps, step => Field( step, "id" ) == "parity-batch" );
        Assert.Equal( "actions/cache/save@v5", Field( save, "uses" ) );
        Assert.Equal( "github.event_name == 'workflow_dispatch' && github.ref == 'refs/heads/main' && inputs.run_integration && inputs.verify_only && !inputs.full_cleanup_review && inputs.rebuild_modules", Field( save, "if" ) );
        Assert.Equal( "bookproof-parity-v1-${{ github.sha }}-${{ github.run_id }}-${{ github.run_attempt }}", Field( save[ "with" ], "key" ) );
        Assert.Contains( steps.TakeWhile( step => step != save ), step => Field( step, "name" ) == "Verify receipts and lock the complete composition" );
        var restore = Assert.Single( Steps( Jobs[ "prepare" ] ), step => Field( step, "name" ) == "Restore previously inspected archives" );
        Assert.Equal( Field( restore[ "with" ], "path" ), Field( save[ "with" ], "path" ) );
        Assert.Equal( "${{ github.event_name == 'workflow_dispatch' && github.ref == 'refs/heads/main' && inputs.run_integration && inputs.verify_only && !inputs.full_cleanup_review && format('bookproof-parity-v1-{0}-', github.sha) || '' }}\nbookproof-batch-v1-", Field( restore[ "with" ], "restore-keys" ) );

        // #675, Checks 2792. Only these two cache fields may refer to integration.
        // Module selection, verification and promotion must run independently of that choice.
        Assert.Same( restore[ "with" ][ "restore-keys" ], IntegrationInput( "prepare" ) );
        Assert.Same( save[ "if" ], IntegrationInput( "module-builds" ) );
        return;

        static YamlScalarNode IntegrationInput( string job ) =>
            Assert.Single( Steps( Jobs[ job ] ).SelectMany( step => step.AllNodes ).OfType<YamlScalarNode>(), node => node.Value?.Contains( "inputs.run_integration" ) == true );
    }

    private static string Commands( YamlNode job ) => string.Join( '\n', Steps( job ).Select( step => Field( step, "run" ) ) );

    private static void RequiresReport( YamlNode job, string report )
    {
        var gate = Assert.Single( Steps( job ), step => Field( step, "uses" ) == "./.github/actions/verification-summary"
            && Field( step[ "with" ], "report" ) == report );
        Assert.Equal( "${{ !cancelled() }}", Field( gate, "if" ) );
        Assert.Null( Field( gate, "continue-on-error" ) );
        Assert.Null( Field( gate[ "with" ], "baseline" ) );
    }

    // #543 and #670. Module-only solutions cannot prove global usage. Check the full graph at hint severity.
    [ Fact ]
    public void GlobalAndIntegrationReportsRequireZeroFindings()
    {
        Assert.False( File.Exists( Path.Combine( Repository.Root, "scripts", "inspectcode-baseline.json" ) ) );
        var global = Load( "code-quality-review.yml" )[ "jobs" ][ "global-inspectcode" ];
        Assert.Contains( "inspectcode BookProof.slnx --no-build --swea --severity=HINT", Commands( global ) );
        RequiresReport( global, "artifacts/inspectcode-global/inspectcode.sarif" );
        RequiresReport( Jobs[ "inspectcode" ], "artifacts/inspectcode/inspectcode.sarif" );
        RequiresReport( Jobs[ "codeql" ], "artifacts/codeql/*.sarif" );
    }

    // #543. Runs 808, 809 and 819 require a serial Debug build and reusable symbol caches.
    [ Fact ]
    public void InspectionCachesFollowTheProjectGraph()
    {
        var job = Jobs[ "inspectcode" ];
        Assert.Equal( "180", Field( job, "timeout-minutes" ) );
        Assert.Contains( "dotnet build BookProof.slnx -c Debug -m:1", Commands( job ) );
        var steps = Steps( job ).ToArray();
        var inspect = Assert.Single( steps, step => Field( step, "id" ) == "inspect" );
        Assert.Equal( "150", Field( inspect, "timeout-minutes" ) );
        Assert.Contains( "--swea --severity=HINT", Field( inspect, "run" ) );
        Assert.Contains( "--caches-home=\"$RUNNER_TEMP/inspectcode-caches\"", Field( inspect, "run" ) );
        var key = Assert.Single( steps, step => Field( step, "id" ) == "inspect-cache" );
        var inputs = Field( key[ "env" ], "INPUT_HASH" );
        foreach ( var path in new[]
        {
            "BookProof.slnx", "Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props", "src/**/*.csproj", "src/**/*.csproj.DotSettings",
            "src/**/GlobalUsings.cs", "src/BookProof.UI/Themes/StudioClasses.cs"
        } )
        {
            Assert.Contains( $"'{path}'", inputs );
        }
        // #675. Retesting unchanged binaries must preserve the symbol cache while a changed archive invalidates it.
        Assert.DoesNotContain( "composition.lock.json", inputs );
        Assert.Equal( "${{ hashFiles('.bookproof/modules/feed/*.nupkg') }}", Field( key[ "env" ], "PACKAGE_HASH" ) );
        Assert.Contains( "-z \"$PACKAGE_HASH\"", Field( key, "run" ) );
        Assert.Contains( "$INPUT_HASH-$PACKAGE_HASH-", Field( key, "run" ) );
        var restore = Assert.Single( steps, step => Field( step, "uses" )?.StartsWith( "actions/cache/restore@", StringComparison.Ordinal ) == true );
        Assert.Equal( "${{ steps.inspect-cache.outputs.prefix }}", Field( restore[ "with" ], "restore-keys" ) );
        var save = Assert.Single( steps, step => Field( step, "uses" )?.StartsWith( "actions/cache/save@", StringComparison.Ordinal ) == true );
        // #703. A restored working index never replaces the actual scan or triggers another upload.
        Assert.Equal( "restore-index", Field( restore, "id" ) );
        Assert.Equal( "${{ steps.inspect-cache.outputs.prefix }}index", Field( restore[ "with" ], "key" ) );
        Assert.Equal( Field( restore[ "with" ], "key" ), Field( save[ "with" ], "key" ) );
        Assert.Equal( "${{ steps.inspect.outcome == 'success' && steps.restore-index.outputs.cache-matched-key == '' }}", Field( save, "if" ) );
    }

    // #670, run 2372: 88 of the 101 findings of the first integrated inspection after the module split were usage rules
    // in shared fixture projects, whose consumers are module tests outside that solution. The integrated inspection
    // takes the producer scope of scripts/integrated-inspection.cjs before it runs. The whole-solution review has every
    // consumer and keeps the usage rules for every project.
    [ Fact ]
    public void IntegratedInspectionScopesUsageRulesBeforeItRuns()
    {
        var steps = Steps( Jobs[ "inspectcode" ] ).ToList();
        var scope = Assert.Single( steps, step => Field( step, "run" )?.Contains( "integrated-inspection", StringComparison.Ordinal ) == true );
        Assert.Equal( "node scripts/integrated-inspection.cjs", Field( scope, "run" ) );
        Assert.Equal( "needs.prepare.outputs.has_modules == 'true'", Field( scope, "if" ) );
        Assert.True( steps.IndexOf( scope ) < steps.FindIndex( step => Field( step, "id" ) == "inspect" ) );
        Assert.DoesNotContain( "integrated-inspection", Commands( Load( "code-quality-review.yml" )[ "jobs" ][ "global-inspectcode" ] ) );
    }

    // #682 and #543. Track moved exclusions and preserve Release through external Print references.
    [ Fact ]
    public void QodanaUsesExistingPathsAndReleaseReferences()
    {
        Assert.Equal( "./.github/workflows/qodana.yml", Field( Jobs[ "qodana" ], "uses" ) );
        var triggers = ( YamlMappingNode ) Load( "qodana.yml" )[ "on" ];
        Assert.True( triggers.Children.ContainsKey( "workflow_call" ) );
        Assert.False( triggers.Children.ContainsKey( "workflow_dispatch" ) );
        var policy = ReadYaml( Path.Combine( Repository.Root, "qodana.yaml" ) );
        Assert.Equal( "Release", Field( policy[ "dotnet" ], "configuration" ) );
        Assert.Contains( "build /data/project/BookProof.slnx -c Release -m:1 -p:ShouldUnsetParentConfigurationAndPlatform=false", Field( policy, "bootstrap" ) );
        var paths = ( ( YamlSequenceNode ) policy[ "exclude" ] )
            .SelectMany( rule => ( YamlSequenceNode ) rule[ "paths" ] )
            .Select( item => item.ToString() )
            .Where( path => path.Split( '/' )[ 0 ] is "src" or "tests" )
            .ToArray();
        Assert.NotEmpty( paths );
        Assert.All( paths, path => Assert.True( Path.Exists( Path.Combine( Repository.Root, path ) ), path ) );
    }

    // #675. Checks 2727 waited behind the periodic scan although neither job can update the baseline.
    [ Fact ]
    public void OnlyQodanaWritersShareTheBaselineLock()
    {
        var job = Load( "qodana.yml" )[ "jobs" ][ "qodana" ];
        var current = Assert.Single( Steps( job ), step => Field( step, "id" ) == "current" );
        const string writer = "!inputs.has_modules && !inputs.periodic && github.ref == 'refs/heads/main' && github.event_name != 'pull_request'";
        Assert.Equal( "${{ " + writer + " }}", Field( current, "if" ) );
        Assert.Equal( "${{ " + writer + " && 'qodana-baseline' || format('qodana-observe-{0}', github.run_id) }}",
            Field( job[ "concurrency" ], "group" ) );
        Assert.Equal( "false", Field( job[ "concurrency" ], "cancel-in-progress" ) );
    }

    // #670 and #675. A periodic review within its allowance cannot authorize a release with outstanding findings.
    [ Fact ]
    public void ReleaseEvidenceRequiresAllSourceChecks()
    {
        var review = Load( "code-quality-review.yml" )[ "jobs" ];
        var gate = review[ "release-evidence" ];
        var dependencies = ( ( YamlSequenceNode ) gate[ "needs" ] ).Children;
        Assert.Equal( [ "dependencies", "global-qodana", "global-inspectcode", "global-codeql" ], dependencies.Select( item => item.ToString() ) );
        Assert.Equal( "github.ref == 'refs/heads/main' && needs.global-qodana.outputs.findings == '0'", Field( gate, "if" ) );
        Assert.Equal( "./.github/workflows/qodana.yml", Field( review[ "global-qodana" ], "uses" ) );
        Assert.Equal( "true", Field( review[ "global-qodana" ][ "with" ], "periodic" ) );
        var scan = Load( "qodana.yml" );
        Assert.Equal( "${{ jobs.qodana.outputs.findings }}", Field( scan[ "on" ][ "workflow_call" ][ "outputs" ][ "findings" ], "value" ) );
        Assert.Equal( "${{ steps.baseline.outputs.count }}", Field( scan[ "jobs" ][ "qodana" ][ "outputs" ], "findings" ) );
        Assert.Equal( "read", Field( Jobs[ "prepare-release" ][ "permissions" ], "actions" ) );
    }

    // #673, #675. An integration rehearsal must verify the release composition and keep packages without publishing them.
    [ Fact ]
    public void VerificationOnlyKeepsPackagingAndSkipsPublication()
    {
        var verify = Workflow[ "on" ][ "workflow_dispatch" ][ "inputs" ][ "verify_only" ];
        Assert.Equal( "boolean", Field( verify, "type" ) );
        Assert.Equal( "true", Field( verify, "default" ) );
        foreach ( var name in new[] { "prepare-release", "release", "publish-pages" } )
        {
            Assert.Contains( "&& !inputs.verify_only &&", Field( Jobs[ name ], "if" ) );
        }

        var desktop = Jobs[ "desktop" ];
        Assert.Contains( "needs.prepare-release.result != 'failure'", Field( desktop, "if" ) );
        var preview = Assert.Single( Steps( desktop ), step => Field( step, "id" ) == "preview" );
        Assert.Contains( "&& !inputs.verify_only &&", Field( preview, "if" ) );
        var artifact = Assert.Single( Steps( desktop ), step => Field( step, "uses" ) == "actions/upload-artifact@v7"
            && Field( step[ "with" ], "path" ) == "artifacts/downloads/*" );
        Assert.Contains( "steps.preview.outcome == 'skipped'", Field( artifact, "if" ) );
        Assert.Contains( "steps.verify-windows.outcome == 'success'", Field( artifact, "if" ) );

        var gate = Steps( Jobs[ "quality-gate" ] ).ToArray();
        Assert.Contains( "!inputs.verify_only &&", Field( gate[ 0 ][ "env" ], "EXPECT_DRAFT" ) );
        Assert.Contains( "test \"$DRAFT\" = skipped", Field( gate[ 0 ], "run" ) );
        Assert.Collection( gate.Skip( 1 ).Select( step => Field( step, "uses" ) ),
            checkout => Assert.Equal( "actions/checkout@v7", checkout ),
            download => Assert.Equal( "actions/download-artifact@v7", download ),
            script => Assert.Equal( "actions/github-script@v9", script ),
            upload => Assert.Equal( "actions/upload-artifact@v7", upload ) );
        Assert.All( gate.Skip( 1 ), step => Assert.Equal( "needs.prepare.outputs.applications != 'true' && (inputs.verify_only || needs.prepare-release.outputs.release_id != '')", Field( step, "if" ) ) );
        Assert.Contains( "verification-summary/release.cjs", Field( gate[ 3 ][ "with" ], "script" ) );
        Assert.Equal( "BookProof-Full-release-composition", Field( gate[ 4 ][ "with" ], "name" ) );
    }

    // #667, #675. Mobile failures must also select the Windows fallback before packaging.
    [ Theory ]
    [ InlineData( "prebuild-quality", "prepare", "module-builds", "native-plan", "module-macos", "intermodule-tests", "autofix", "qodana", "inspectcode", "codeql" ) ]
    [ InlineData( "checks", "prepare", "prebuild-quality", "test", "test-macos", "browser", "qodana", "inspectcode", "codeql", "android", "ios", "ios-smoke" ) ]
    [ InlineData( "quality-gate", "prepare", "checks", "desktop", "prepare-release", "android", "ios", "ios-smoke" ) ]
    [ InlineData( "release", "prepare", "prepare-release", "desktop", "quality-gate" ) ]
    public void InspectionGatesReachRelease( string job, params string[] needs )
    {
        AssertDependencies( job, needs );
        switch ( job )
        {
            case "prebuild-quality":
                var script = Commands( Jobs[ job ] );
                Assert.Contains( "test \"$NATIVE_RESULT\" = success", script );
                Assert.Contains( "test \"$MODULE_RESULT\" = skipped", script );
                break;
            case "release":
                Assert.Contains( Steps( Jobs[ job ] ), step => Field( step, "env" ) != null
                    && Field( step[ "env" ], "PACKAGES_RESULT" ) == "${{ needs.quality-gate.result }}" );
                break;
        }
    }

    // #575, #675. Runs 2390 and 2393 lost the second simulator after the first one passed.
    [ Fact ]
    public void BothSimulatorFamiliesTestTheSameBundleOnSeparateRunners()
    {
        AssertDependencies( "ios-smoke", [ "ios" ] );
        var smoke = Jobs[ "ios-smoke" ];
        var strategy = smoke[ "strategy" ];
        Assert.Equal( "false", Field( strategy, "fail-fast" ) );
        var families = ( YamlSequenceNode ) strategy[ "matrix" ][ "family" ];
        Assert.Equal( [ "iPhone", "iPad" ], families.Children.Select( node => node.ToString() ) );

        var upload = Assert.Single( Steps( Jobs[ "ios" ] ), step => Field( step, "uses" ) == "actions/upload-artifact@v7" );
        var download = Assert.Single( Steps( smoke ), step => Field( step, "uses" ) == "actions/download-artifact@v7" );
        Assert.Equal( Field( upload[ "with" ], "name" ), Field( download[ "with" ], "name" ) );
        var launch = Assert.Single( Steps( smoke ), step => Field( step, "uses" ) == "actions/github-script@v9" );
        Assert.Equal( "${{ matrix.family }}", Field( launch[ "env" ], "BOOKPROOF_IOS_FAMILY" ) );
        var gate = Steps( Jobs[ "quality-gate" ] ).First();
        Assert.Equal( "${{ needs.ios-smoke.result }}", Field( gate[ "env" ], "IOS_SMOKE" ) );
        Assert.Contains( "test \"$IOS_SMOKE\" = success", Field( gate, "run" ) );
    }

    private static void AssertDependencies( string job, string[] expected ) =>
        Assert.Equal( expected, ( ( YamlSequenceNode ) Jobs[ job ][ "needs" ] ).Children.Select( node => node.ToString() ) );
}
