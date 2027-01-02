using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;
using YamlDotNet.RepresentationModel;

namespace Vipl.BookProof.Build.Tests;

public sealed partial class WorkflowTests
{
    private const string RestoreComposition = "./.github/actions/restore-module-composition";

    [ GeneratedRegex( @"\bdotnet (?:build|run|publish|restore|test)\b|scripts/dependency-report\.cjs" ) ]
    private static partial Regex BuildCommand();

    private static IEnumerable<YamlNode> DesktopSteps() =>
        Steps( ReadYaml( Path.Combine( Repository.Root, ".github", "actions", "desktop-package", "action.yml" ) )[ "runs" ] );

    // #63. The child starts in a new working directory. Preserve evidence even when a native dialog fails.
    [ Theory ]
    [ InlineData( "win-x64", "inputs.rid == 'win-x64'", "Resolve-Path" ) ]
    [ InlineData( "macos", "${{ !cancelled() && steps.build.outcome == 'success' }}", "$GITHUB_WORKSPACE/" ) ]
    public void NativeDesktopUsesAnAbsoluteProgramAndRetainsPictures( string platform, string condition, string root )
    {
        var windows = platform == "win-x64";
        var steps = ( windows ? DesktopSteps() : Steps( Jobs[ "macos-checks" ] ) ).ToList();
        var check = Assert.Single( steps, step => Field( step, "id" ) == "native" );
        Assert.Equal( condition, Field( check, "if" ) );
        Assert.Null( Field( check, "continue-on-error" ) );
        var command = Field( check, "run" );
        Assert.Contains( root, command );
        Assert.Contains( "scripts/native-desktop.cjs", command );
        Assert.Contains( "samples/revision.epub", command );
        Assert.DoesNotContain( "Remove-Item", command );
        if ( windows )
        {
            var verify = Assert.Single( steps, step => Field( step, "id" ) == "verify-windows" );
            Assert.True( steps.IndexOf( check ) < steps.IndexOf( verify ) );
        }

        // #675: on Windows the crash report must be collected before the evidence upload.
        var next = steps.IndexOf( check ) + 1;
        const string pictures = "${{ runner.temp }}/native-desktop/*.png";
        // #764. Keep the executable identity alongside screenshots and crash reports.
        const string evidence = "${{ runner.temp }}/native-desktop/evidence.json";
        const string crashes = "${{ runner.temp }}/native-desktop/BookProof-crash-*.txt";
        if ( windows )
        {
            Assert.Contains( "git rev-parse HEAD", command );
            Assert.Contains( "Get-FileHash -Algorithm SHA256", command );
            Assert.Contains( "evidence.json", command );
            Assert.Contains( "exit $result", command );
            var collect = steps[ next ++ ];
            Assert.Equal( "${{ failure() && steps.native.outcome == 'failure' }}", Field( collect, "if" ) );
            Assert.Contains( "BookProof-crash-*.txt", Field( collect, "run" ) );
            Assert.Contains( "Copy-Item", Field( collect, "run" ) );
        }

        var upload = steps[ next ];
        Assert.Equal( "actions/upload-artifact@v7", Field( upload, "uses" ) );
        Assert.Contains( "steps.native.outcome == 'failure'", Field( upload, "if" ) );
        Assert.Equal( $"native-desktop-{platform}", Field( upload[ "with" ], "name" ) );
        Assert.Equal( windows ? string.Join( "\n", pictures, evidence, crashes ) : pictures, Field( upload[ "with" ], "path" )?.TrimEnd() );
    }

    // #687 and #675. Linux skipped the native round trip in 2596. A skipped check must not certify either package.
    [ Theory ]
    [ InlineData( "Windows", "win-x64", "$counts.total -ne '1' -or $counts.passed -ne '1'" ) ]
    [ InlineData( "Linux", "linux-x64", "@total=\"1\" and @passed=\"1\"" ) ]
    public void PackageRequiresNativeStoreEvidence( string system, string runtime, string counters )
    {
        var steps = DesktopSteps().ToList();
        var check = Assert.Single( steps, step => Field( step, "name" ) == $"Verify the {system} credential store" );
        var publish = Assert.Single( steps, step => Field( step, "name" ) == "Publish self-contained app" );
        Assert.True( steps.IndexOf( check ) < steps.IndexOf( publish ) );
        Assert.Equal( $"inputs.rid == '{runtime}' && inputs.modules == 'true'", Field( check, "if" ) );
        var command = Field( check, "run" );
        Assert.Contains( "-p:BookProofUsePrebuiltModules=true", command );
        Assert.Contains( "DesktopStoreSuite.StoreOfThisSystem", command );
        Assert.Contains( counters, command );
    }

    // #687. The Linux job must not touch the runner's own keyring.
    [ Fact ]
    public void LinuxPackageRequiresPrivateKeyring()
    {
        var check = Assert.Single( DesktopSteps(), step => Field( step, "name" ) == "Verify the Linux credential store" );
        var command = Field( check, "run" );
        Assert.Contains( "dbus-run-session", command );
        Assert.Contains( "gnome-keyring-daemon --unlock", command );
        Assert.Contains( "XDG_DATA_HOME=", command );
    }

    // #664 and #675. Every host must verify its own restore, including each published desktop runtime.
    [ Fact ]
    public void PlatformBuildsRecordPackageEvidence()
    {
        var inputs = Jobs.Values
            .Where( job => Field( job, "uses" ) is null )
            .SelectMany( Steps )
            .Concat( DesktopSteps() )
            .Where( step => Field( step, "uses" ) == "./.github/actions/product-composition" )
            .Select( step => step[ "with" ] )
            .ToDictionary( node => Field( node, "platform" )! );
        Assert.Equal( [ "Android", "App", "Browser", "Reading.Contracts", "iOS" ], inputs.Keys.Order( StringComparer.Ordinal ) );
        Assert.Equal( "${{ inputs.rid }}", Field( inputs[ "App" ], "runtime" ) );
        Assert.Equal( "linux-x64", Field( inputs[ "Reading.Contracts" ], "runtime" ) );
    }

    // #522, #667 and #675. Check every workflow. Only the architecture project runs before the package plan.
    [ Fact ]
    public void PrintConsumersHaveSourcesOrVerifiedPackages()
    {
        var directory = Path.Combine( Repository.Root, ".github", "workflows" );
        foreach ( var file in Directory.EnumerateFiles( directory, "*.yml" ) )
        {
            var workflow = Path.GetFileName( file );
            foreach ( var ( key, job ) in ( ( YamlMappingNode ) Load( workflow )[ "jobs" ] ).Children )
            {
                if ( Field( job, "uses" ) is not null )
                    continue;
                var steps = Steps( job ).ToList();
                if ( key.ToString() == "module-macos" )
                {
                    steps.AddRange( NativeSteps() );
                }
                var commands = steps.Select( step => Field( step, "run" ) ?? "" ).ToArray();
                var count = commands.Sum( command => BuildCommand().Count( command ) );
                if ( count == 0 )
                    continue;
                var restore = steps.FindIndex( step => Field( step, "uses" ) == RestoreComposition );
                var build = Array.FindIndex( commands, command => BuildCommand().IsMatch( command ) );
                if ( workflow == "module.yml" && key.ToString() == "verify" )
                {
                    Assert.Equal( 1, count );
                    Assert.Equal( "dotnet build tools/BookProof.ModuleBuild -c Release -m:1", commands[ build ] );
                    continue;
                }
                switch ( workflow == "build.yml" ? key.ToString() : "" )
                {
                    case "module-builds":
                        // #666. Only the standalone archive verifier can run before the locked composition exists.
                        Assert.Equal( 1, count );
                        Assert.Equal( "node scripts/module-plan.cjs | dotnet run --project tools/BookProof.ModuleBuild -c Release -- lock", commands[ build ] );
                        var verifier = XElement.Load( Path.Combine( Repository.Root, "tools/BookProof.ModuleBuild/BookProof.ModuleBuild.csproj" ) );
                        Assert.Empty( verifier.Descendants( "ProjectReference" ) );
                        Assert.Empty( verifier.Descendants( "BookProofModuleReference" ) );
                        break;
                    case "prepare":
                        // #670. Only the standalone archive verifier may follow the boundary test here.
                        Assert.Equal( 2, count );
                        Assert.Contains( "dotnet build tools/BookProof.ModuleBuild -c Release -m:1", commands );
                        Assert.StartsWith( "dotnet test tests/BookProof.Architecture.Tests ", commands[ build ] );
                        Assert.True( build < steps.FindIndex( step => Field( step, "id" ) == "module-plan" ) );
                        Assert.Null( Field( steps[ build ], "if" ) );
                        break;
                    case "gui-linux" or "gui-macos" or "gui-windows" or "inspectcode" or "codeql":
                        Assert.Equal( "${{ needs.prepare.outputs.has_prebuilt_print != 'true' }}", Submodules( steps ) );
                        Assert.True( restore >= 0 && restore < build );
                        Assert.Equal( "needs.prepare.outputs.has_modules == 'true'", Field( steps[ restore ], "if" ) );
                        break;
                    case "intermodule-tests":
                        // #667. Exercise the locked packages before publishing the trimmed reader.
                        var publish = Array.FindIndex( commands, command => command.Contains( "dotnet publish tests/BookProof.Reading.Contracts" ) );
                        Assert.True( restore >= 0 && restore < build && build < publish );
                        Assert.Equal( 2, count );
                        Assert.Contains( "dotnet test", commands[ build ] );
                        Assert.Contains( "-p:BookProofBuildingModule=contract.$CONTRACT_ID", commands[ build ] );
                        Assert.Contains( "-p:BookProofBuildingModule=contract.reading-edition", commands[ publish ] );
                        Assert.Contains( "-p:BookProofTrimReader=true", commands[ publish ] );
                        var results = steps.FindIndex( step => Field( step, "name" ) == "Retain contract results" );
                        Assert.True( build < results && results < publish );
                        Assert.Contains( "steps.contract-test.outcome == 'failure'", Field( steps[ results ], "if" ) );
                        Assert.EndsWith( "/*.trx", Field( steps[ results ][ "with" ], "path" ) );
                        break;
                    case "module-macos":
                        Assert.True( restore >= 0 && restore < build );
                        Assert.Equal( "true", Field( steps[ build ][ "env" ], "BookProofModulePackageTest" ) );
                        break;
                    default:
                        Assert.Equal( "true", Submodules( steps ) );
                        break;
                }
            }
        }
    }

    private static string? Submodules( IEnumerable<YamlNode> steps )
    {
        var checkout = Assert.Single( steps, step => Field( step, "uses" )?.StartsWith( "actions/checkout@", StringComparison.Ordinal ) == true );
        return Field( checkout[ "with" ], "submodules" );
    }

    // #675 and #703. Run 2479 restored another composition's index. Four later indexes used 9.19 GB.
    // Always inspect the restored composition without reading or writing a shared Rider index.
    [ Fact ]
    public void QodanaScansVerifiedPackagesWithoutSharedIndexes()
    {
        var steps = Steps( Load( "qodana.yml" )[ "jobs" ][ "qodana" ] ).ToList();
        var scan = Assert.Single( steps, step => Field( step, "name" ) == "Qodana Scan" );
        var restore = Assert.Single( steps, step => Field( step, "uses" ) == RestoreComposition );
        Assert.True( steps.IndexOf( restore ) < steps.IndexOf( scan ) );
        var inputs = scan[ "with" ];
        Assert.Equal( "false", Field( inputs, "use-caches" ) );
        Assert.Null( Field( inputs, "primary-cache-key" ) );
        Assert.Null( Field( inputs, "additional-cache-key" ) );
        Assert.Equal( "true", Field( inputs, "upload-result" ) );
        Assert.Equal( "false", Field( inputs, "pr-mode" ) );
    }

    // #522 and #667. Reusable Qodana keeps a complete source checkout unless the caller supplies Print.
    [ Fact ]
    public void QodanaDefaultsToPrintSources()
    {
        var workflow = Load( "qodana.yml" );
        var input = workflow[ "on" ][ "workflow_call" ][ "inputs" ][ "has_prebuilt_print" ];
        AssertOptIn( input );
        var steps = Steps( workflow[ "jobs" ][ "qodana" ] ).ToList();
        Assert.Equal( "${{ !inputs.has_prebuilt_print }}", Submodules( steps ) );
        // #675. In run 2863 checkout stalled before the integrated scan. Bound the fetch without accepting a partial checkout.
        var checkout = steps[ 0 ];
        Assert.Equal( "actions/checkout@v7", Field( checkout, "uses" ) );
        Assert.Equal( "5", Field( checkout, "timeout-minutes" ) );
        Assert.Equal( "0", Field( checkout[ "with" ], "fetch-depth" ) );
        Assert.Null( Field( checkout, "continue-on-error" ) );
        var restore = Assert.Single( steps, step => Field( step, "uses" ) == RestoreComposition );
        Assert.Equal( "inputs.has_modules", Field( restore, "if" ) );
        Assert.Equal( "${{ needs.prepare.outputs.has_prebuilt_print == 'true' }}", Field( Jobs[ "qodana" ][ "with" ], "has_prebuilt_print" ) );
    }
}
