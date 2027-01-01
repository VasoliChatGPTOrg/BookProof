using Xunit;
using YamlDotNet.RepresentationModel;

namespace Vipl.BookProof.Build.Tests;

public sealed partial class WorkflowTests
{
    // #703. Runs 2839 and 2840 scheduled the same Dependabot update on both push and pull_request.
    [ Fact ]
    public void DependabotUpdatesUseOnlyThePullRequestChecks()
    {
        var events = Workflow[ "on" ];
        var branches = Assert.IsType<YamlSequenceNode>( events[ "push" ][ "branches" ] );
        Assert.Equal( [ "**", "!dependabot/**" ], branches.Select( item => item.ToString() ) );
        Assert.IsType<YamlScalarNode>( events[ "pull_request" ] );
        Assert.Equal( "v*", events[ "push" ][ "tags" ][ 0 ].ToString() );
    }

    // #670 and #675. Manual reviews and retries must not enqueue another full verification or publish a release.
    [ Fact ]
    public void MonthlyReviewRequestsOneCleanVerification()
    {
        var review = Load( "code-quality-review.yml" );
        Assert.Equal( "41 9 1 * *", Field( review[ "on" ][ "schedule" ][ 0 ], "cron" ) );
        var job = review[ "jobs" ][ "clean-verification" ];
        Assert.Equal( "github.event_name == 'schedule' && github.ref == 'refs/heads/main' && github.run_attempt == '1'", Field( job, "if" ) );
        Assert.Equal( "write", Field( job[ "permissions" ], "actions" ) );
        var request = Assert.Single( Steps( job ) );
        Assert.Equal( "gh workflow run build.yml --repo \"$GITHUB_REPOSITORY\" --ref main -f rebuild_modules=true -f run_integration=true -f verify_only=true -f keep=true",
            Field( request, "run" ) );
    }

    // #665. A manual rebuild must bypass both package caches and every saved test result in every wave.
    [ Fact ]
    public void FullRebuildBypassesVerificationCachesOnlyOnRequest()
    {
        const string input = "rebuild_modules";
        var worker = Load( "module.yml" );
        AssertOptIn( Workflow[ "on" ][ "workflow_dispatch" ][ "inputs" ][ input ] );
        AssertOptIn( worker[ "on" ][ "workflow_call" ][ "inputs" ][ input ] );
        var waves = Jobs.Values.Where( job => Field( job, "uses" ) == "./.github/workflows/module.yml" ).ToArray();
        Assert.NotEmpty( waves );
        Assert.All( waves, wave => Assert.Equal( "${{ inputs.rebuild_modules || false }}", Field( wave[ "with" ], input ) ) );

        foreach ( var job in new[]
        {
            Jobs[ "prepare" ], worker[ "jobs" ][ "verify" ], Jobs[ "intermodule-tests" ]
        } )
        {
            var restore = Assert.Single( Steps( job ),
                step => Field( step, "uses" )?.StartsWith( "actions/cache/restore@", StringComparison.Ordinal ) == true
                && Field( step[ "with" ], "path" ) is not ( ".bookproof/last-composition.json" or ".bookproof/semantic-cache" ) );
            Assert.Equal( "${{ !inputs.rebuild_modules }}", Field( restore, "if" ) );
        }

        // #675. Native suites restore each pass marker inside the composite action.
        var marker = Assert.Single( NativeSteps(),
            step => Field( step, "uses" )?.StartsWith( "actions/cache/restore@", StringComparison.Ordinal ) == true );
        Assert.Equal( ".bookproof/module-macos.pass", Field( marker[ "with" ], "path" ) );
        Assert.Equal( "${{ inputs.reuse == 'true' }}", Field( marker, "if" ) );
    }

    // #703. A manual clean build must never reuse scoped analysis. Never publish evidence from untrusted branches.
    [ Fact ]
    public void SemanticEvidenceHonorsFullRebuildAndTrustedWriters()
    {
        var steps = Steps( Load( "module.yml" )[ "jobs" ][ "verify" ] ).ToList();
        var restore = Assert.Single( steps, step => Field( step, "id" ) == "semantic" );
        Assert.Equal( "${{ !inputs.rebuild_modules && steps.receipt.outputs.verified == 'false' && github.ref == 'refs/heads/main' && github.event_name == 'push' }}", Field( restore, "if" ) );
        var worker = Assert.Single( steps, step => Field( step, "id" ) == "worker" );
        const string mode = "${{ !inputs.rebuild_modules && github.event_name == 'push' && 'reuse' || " +
            "inputs.rebuild_modules && github.event_name == 'workflow_dispatch' && 'observe' || 'off' }}";
        Assert.Equal( mode, Field( worker[ "env" ], "BOOKPROOF_IMPACT" )?.ReplaceLineEndings( " " ), ignoreWhiteSpaceDifferences: true );
        Assert.Equal( "${{ steps.semantic.outputs.cache-matched-key }}", Field( worker[ "env" ], "IMPACT_MATCH" ) );
        var save = Assert.Single( steps, step => Field( step, "name" ) == "Cache verified scoped analysis" );
        Assert.Equal( "steps.worker.outputs.semantic != '' && github.ref == 'refs/heads/main' && github.event_name != 'pull_request'", Field( save, "if" ) );
        Assert.True( steps.IndexOf( restore ) < steps.IndexOf( worker ) && steps.IndexOf( worker ) < steps.IndexOf( save ) );
    }

    // #666, #670. Only verified receipts can skip the scanners. Prefetch in parallel with tool installation (run 1799).
    [ Fact ]
    public void ModuleCacheMissControlsInspection()
    {
        var steps = Steps( Load( "module.yml" )[ "jobs" ][ "verify" ] ).ToList();
        var cache = steps.FindIndex( step => Field( step, "id" ) == "receipt" );
        var prefetch = steps.FindIndex( step => Field( step, "name" ) == "Prefetch Qodana during tool installation" );
        var tools = steps.FindIndex( step => Field( step, "name" ) == "Install module inspection tools" );
        var code = steps.FindIndex( step => Field( step, "id" ) == "codeql" );
        var run = steps.FindIndex( step => Field( step, "run" ) == "node scripts/module-worker.cjs" );
        Assert.True( cache >= 0 && cache < prefetch && prefetch < tools && tools < code && code < run );
        Assert.Contains( ".status(core)", Field( steps[ cache ][ "with" ], "script" ) );
        Assert.Contains( "github/codeql-action/setup-codeql@", Field( steps[ code ], "uses" ) );
        foreach ( var index in new[] { prefetch, tools, code, run } )
        {
            Assert.Equal( "steps.receipt.outputs.verified == 'false'", Field( steps[ index ], "if" ) );
        }
        var command = Field( steps[ prefetch ], "run" );
        Assert.Contains( "scripts/scoped-quality.cjs", command );
        Assert.Contains( "docker pull --quiet \"$image\"", command );
        Assert.EndsWith( "&", command?.TrimEnd() );
        Assert.DoesNotContain( "QODANA_TOKEN", command );
    }
}
