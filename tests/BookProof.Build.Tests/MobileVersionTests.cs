using System.Xml.Linq;
using Xunit;
using static Vipl.BookProof.Build.Tests.Repository;

namespace Vipl.BookProof.Build.Tests;

// #481, 1ed46af9, #667. Keep the shared mobile display version contract from tests/ci/test_build_version.py.
public sealed partial class MobileVersionTests
{
    // #691, transferred from #576. The iPhone and iPad smoke jobs consume the Release simulator app.
    [ Theory ]
    [ InlineData( "Release", "iossimulator-arm64", "partial" ) ]
    [ InlineData( "Debug", "iossimulator-x64", "copy" ) ]
    public async Task SimulatorTrimmingFollowsConfiguration( string configuration, string runtime, string expected )
    {
        var mode = await RunAsync( Root, 0, "dotnet", "msbuild", "src/BookProof.iOS", "-nologo", "-getProperty:TrimMode",
            $"-p:Configuration={configuration}", $"-p:RuntimeIdentifier={runtime}" );
        Assert.Equal( expected, mode.Trim() );
    }

    [ Fact ]
    public void MobileHeadsInheritTheSharedDisplayVersion()
    {
        string[] platforms = [ "-android", "-ios", "-maccatalyst" ];
        var heads = Directory.EnumerateDirectories( Path.Combine( Root, "src" ) )
            .SelectMany( directory => Directory.EnumerateFiles( directory, "*.csproj" ) )
            .Select( path => XDocument.Load( path, LoadOptions.SetBaseUri ) )
            .Where( project => project.Descendants( "TargetFramework" ).Any( target =>
                platforms.Any( platform => target.Value.Trim().EndsWith( platform, StringComparison.Ordinal ) ) ) )
            .ToArray();
        Assert.Contains( heads, head => head.BaseUri.EndsWith( "BookProof.Android.csproj", StringComparison.Ordinal ) );
        Assert.Contains( heads, head => head.BaseUri.EndsWith( "BookProof.iOS.csproj", StringComparison.Ordinal ) );
        Assert.All( heads, head => Assert.Empty( head.Descendants( "ApplicationDisplayVersion" ) ) );
    }

    [ Fact ]
    public void SharedVersionUsesTheBuildNumberOrLocalRelease()
    {
        var versions = XDocument.Load( Path.Combine( Root, "Directory.Build.props" ) )
            .Descendants( "ApplicationDisplayVersion" )
            .ToDictionary( item => item.Attribute( "Condition" )!.Value.Replace( " ", "" ), item => item.Value );
        Assert.Equal( "$(BuildVersion)", versions[ "'$(BuildVersion)'!=''" ] );
        Assert.Matches( @"^\d+\.\d+\.\d+$", versions[ "'$(BuildVersion)'==''" ] );
    }
}
