using System.Reflection;
using System.Xml.Linq;
using Xunit;

namespace Vipl.BookProof.Build.Tests;

// #481, 1ed46af9, #667. Keep the shared mobile display version contract from tests/ci/test_build_version.py.
public sealed partial class MobileVersionTests
{
    private static readonly string Root = typeof( MobileVersionTests ).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single( item => item.Key == "RepositoryRoot" ).Value!;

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
