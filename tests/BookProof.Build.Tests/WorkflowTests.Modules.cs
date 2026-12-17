using Xunit;

namespace Vipl.BookProof.Build.Tests;

public sealed partial class WorkflowTests
{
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
