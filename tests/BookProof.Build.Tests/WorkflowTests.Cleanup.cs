using System.Xml.Linq;
using Xunit;
using YamlDotNet.RepresentationModel;

namespace Vipl.BookProof.Build.Tests;

public sealed partial class WorkflowTests
{
    // #666. Automated cleanup may not reorder members or change their API.
    [ Fact ]
    public void SafeProfilePreservesMemberShape()
    {
        var settings = XElement.Load( Path.Combine( Repository.Root, "BookProof.slnx.DotSettings" ) );
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var node = Assert.Single( settings.Elements(), item =>
            item.Attribute( xaml + "Key" )?.Value.Contains( "BookProof_0020Safe", StringComparison.Ordinal ) == true );
        var profile = XElement.Parse( node.Value );
        Assert.Equal( "BookProof Safe", ( string? ) profile.Attribute( "name" ) );
        foreach ( var flag in new[]
        {
            "CSUseAutoProperty", "CSMakeFieldReadonly", "CSMakeAutoPropertyGetOnly", "CSReorderTypeMembers"
        } )
        {
            Assert.Equal( "False", profile.Element( flag )?.Value );
        }
    }

    // #666. Full cleanup produces a review artifact only. The verified path alone can push.
    [ Fact ]
    public void BroadCleanupCannotPublishOrMoveTheBaseline()
    {
        var review = Jobs[ "cleanup-review" ];
        Assert.Contains( "inputs.full_cleanup_review", Field( review, "if" ) );
        var text = string.Join( '\n', review.AllNodes.OfType<YamlScalarNode>().Select( node => node.Value ) );
        Assert.Contains( "Built-in: Full Cleanup", text );
        Assert.DoesNotContain( "JetBrains/qodana-action", text );
        Assert.DoesNotContain( "QODANA_BASELINE_TOKEN", text );
        Assert.DoesNotContain( "git push", text );
        Assert.Null( Field( Workflow[ "on" ], "pull_request_target" ) );
        Assert.DoesNotContain( Workflow.AllNodes.OfType<YamlScalarNode>(), node => node.Value?.Contains( "steps.enabled.outputs.enabled" ) == true );
        var automatic = Jobs[ "autofix" ];
        // #675, run 2497. Retain verified modules but avoid expensive integrated analysis after a policy failure.
        Assert.Contains( "needs.source-checks.result == 'success'", Field( automatic, "if" ) );
        Assert.Equal( [ "prepare", "module-builds", "intermodule-tests", "source-checks" ], ( ( YamlSequenceNode ) automatic[ "needs" ] ).Select( item => item.ToString() ) );
        var publish = Assert.Single( Steps( automatic ), step => Field( step, "id" ) == "publish" );
        Assert.Contains( "secrets.AUTOFIX_TOKEN", Field( publish[ "env" ], "GH_TOKEN" ) );
        Assert.Contains( "git push origin \"HEAD:$GITHUB_REF\"", Field( publish, "run" ) );
    }

    // #696, run 924. Optional ancestors can be skipped. A replacement commit needs its own verification.
    [ Theory ]
    [ InlineData( "qodana" ) ]
    [ InlineData( "inspectcode" ) ]
    [ InlineData( "codeql" ) ]
    public void AnalyzersRequireTheVerifiedCommit( string job )
    {
        Assert.Equal( [ "prepare", "autofix" ], ( ( YamlSequenceNode ) Jobs[ job ][ "needs" ] ).Select( item => item.ToString() ) );
        Assert.Equal( "${{ !cancelled() && needs.prepare.result == 'success' && needs.autofix.result == 'success' && needs.autofix.outputs.pushed != 'true' }}",
            Field( Jobs[ job ], "if" ) );
    }

    // #696. A skipped optional ancestor must not suppress checks after the direct gates pass.
    // #696, run 2370 (53086bd17): every module was already verified, the unused module waves were skipped, and the
    // implicit success() check skipped the inter-module and macOS module tests, so cleanup and the analyzers never
    // started although the module composition had passed. Both jobs carry the explicit guard.
    [ Theory ]
    [ InlineData( "intermodule-tests", "module-builds" ) ]
    [ InlineData( "native-plan", "module-builds" ) ]
    [ InlineData( "module-macos", "module-builds", "native-plan" ) ]
    [ InlineData( "linux-checks", "prebuild-quality" ) ]
    [ InlineData( "gui-linux", "prebuild-quality" ) ]
    [ InlineData( "gui-windows", "prebuild-quality" ) ]
    [ InlineData( "macos-checks", "prebuild-quality" ) ]
    [ InlineData( "gui-macos", "prebuild-quality" ) ]
    [ InlineData( "browser", "prebuild-quality", "integration-tests" ) ]
    [ InlineData( "android", "prebuild-quality", "integration-tests" ) ]
    [ InlineData( "ios", "prebuild-quality", "integration-tests" ) ]
    [ InlineData( "prepare-release", "checks" ) ]
    [ InlineData( "publish-pages", "quality-gate" ) ]
    public void DirectChecksControlPublication( string job, params string[] gates )
    {
        AssertDependencies( job, [ "prepare", .. gates ] );
        var condition = Field( Jobs[ job ], "if" );
        Assert.StartsWith( "${{ !cancelled() && ", condition );
        Assert.Contains( "needs.prepare.result == 'success'", condition );
        Assert.All( gates, gate => Assert.Contains( $"needs.{gate}.result == 'success'", condition ) );
    }
}
