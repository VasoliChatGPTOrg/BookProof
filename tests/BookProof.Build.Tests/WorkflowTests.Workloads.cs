using Xunit;
using YamlDotNet.RepresentationModel;

namespace Vipl.BookProof.Build.Tests;

public sealed partial class WorkflowTests
{
    // #513 and #675. A workflow pin can leave self-contained applications on an older runtime after servicing.
    [ Theory ]
    [ InlineData( "build.yml" ) ]
    [ InlineData( "applications.yml" ) ]
    [ InlineData( "module.yml" ) ]
    [ InlineData( "code-quality-review.yml" ) ]
    [ InlineData( "qodana.yml" ) ]
    public void WorkflowUsesRepositorySdk( string file )
    {
        var jobs = ( YamlMappingNode ) Load( file )[ "jobs" ];
        var installs = jobs.Children.Values
            .Where( job => Field( job, "uses" ) is null )
            .SelectMany( Steps )
            .Where( step => Field( step, "uses" )?.StartsWith( "actions/setup-dotnet@", StringComparison.Ordinal ) == true )
            .ToArray();
        Assert.NotEmpty( installs );
        foreach ( var step in installs )
        {
            Assert.Equal( "global.json", Field( step[ "with" ], "global-json-file" ) );
            Assert.Null( Field( step[ "with" ], "dotnet-version" ) );
        }
    }

    // #518 and #675. Run 2378 paired a newer iOS workload with an older Xcode. Run 2501 verified this set.
    [ Theory ]
    [ InlineData( "android", "android" ) ]
    [ InlineData( "browser", "wasm-tools" ) ]
    [ InlineData( "ios", "ios" ) ]
    public void PlatformWorkloadsUseTheVerifiedSet( string job, string workload )
    {
        Assert.Equal( "11.0.101.2", Field( Workflow[ "env" ], "BOOKPROOF_WORKLOAD_VERSION" ) );
        Assert.Contains( $"dotnet workload install {workload} --version \"$BOOKPROOF_WORKLOAD_VERSION\"", Commands( Jobs[ job ] ) );
    }

    // #518. Both simulator families must launch with the developer tools that built the app.
    [ Fact ]
    public void SimulatorUsesTheMatchingXcode()
    {
        Assert.Equal( "27.3", Field( Workflow[ "env" ], "BOOKPROOF_XCODE" ) );
        var ios = Jobs[ "ios" ];
        Assert.Contains( "\"$xcode\" != \"$BOOKPROOF_XCODE\"", Commands( ios ) );
        Assert.Equal( "${{ steps.xcode.outputs.developer }}", Field( ios[ "outputs" ], "developer" ) );
        Assert.Contains( Steps( Jobs[ "ios-smoke" ] ), step => Field( step, "name" )?.StartsWith( "Launch the demo", StringComparison.Ordinal ) == true
            && Field( step[ "env" ], "DEVELOPER_DIR" ) == "${{ needs.ios.outputs.developer }}" );
    }
}
