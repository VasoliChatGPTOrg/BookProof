using Xunit;

namespace Vipl.BookProof.Build.Tests;

public sealed partial class WorkflowTests
{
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
            Jobs[ "prepare" ], worker[ "jobs" ][ "verify" ], Jobs[ "intermodule-tests" ], Jobs[ "module-macos" ]
        } )
        {
            var restore = Assert.Single( Steps( job ), step => Field( step, "uses" )?.StartsWith( "actions/cache/restore@", StringComparison.Ordinal ) == true
                && Field( step[ "with" ], "path" ) != ".bookproof/last-composition.json" );
            Assert.Equal( "${{ !inputs.rebuild_modules }}", Field( restore, "if" ) );
        }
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
