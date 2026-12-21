using System.Text.Json;
using System.Xml.Linq;
using Xunit;
using static Vipl.BookProof.Build.Tests.Repository;

namespace Vipl.BookProof.Build.Tests;

public sealed class ProjectPolicyTests
{
    private static XElement Project( string module ) => XElement.Load( Source( module, $"BookProof.{module}.csproj" ) );

    private const string NativeSkiaPrefix = "SkiaSharp.NativeAssets.";

    private static XElement SharedProperties => XElement.Load( Path.Combine( Root, "Directory.Build.props" ) );

    private static IEnumerable<string> SourceProjects => Directory.EnumerateDirectories( Path.Combine( Root, "src" ) ).SelectMany( folder => Directory.EnumerateFiles( folder, "*.csproj" ) );

    // #650 and #663. Core must build without a generator, other projects or external packages.
    [ Fact ]
    public void CoreRemainsIndependentOfRendering()
    {
        var core = Project( "Core" );
        Assert.Empty( core.Descendants( "BookProofModuleReference" ) );
        Assert.Empty( core.Descendants( "ProjectReference" ) );
        Assert.Empty( core.Descendants( "PackageReference" ) );
        var sources = Files( "*.cs" ).Where( file => file.Split( Path.DirectorySeparatorChar ).Contains( "BookProof.Core" ) ).ToArray();
        Assert.NotEmpty( sources );
        foreach ( var file in sources )
        {
            var code = File.ReadAllText( file );
            Assert.DoesNotContain( "using Vipl.BookProof.App", code );
            Assert.DoesNotContain( "using Avalonia", code );
        }
    }

    // #514. A generator runs in the compiler even for projects with a different target framework.
    [ Fact ]
    public void CompilerReferencesPinTheirFramework()
    {
        Assert.Empty( XElement.Load( Path.Combine( Root, "Directory.Build.props" ) ).Descendants( "TargetFramework" ) );
        Assert.Equal( "netstandard2.0", Project( "Generators" ).Element( "PropertyGroup" )?.Element( "TargetFramework" )?.Value );
        var count = 0;
        foreach ( var file in Files( "*.csproj" ) )
        {
            var project = XElement.Load( file );
            Assert.True( project.Descendants().Any( item => item.Name.LocalName is "TargetFramework" or "TargetFrameworks" && !string.IsNullOrWhiteSpace( item.Value ) ), file );
            foreach ( var edge in project.Descendants( "ProjectReference" ).Concat( project.Descendants( "BookProofModuleReference" ) ) )
            {
                var path = edge.Attribute( "ProjectPath" ) ?? edge.Attribute( "Include" );
                if ( path?.Value.EndsWith( "BookProof.Generators.csproj", StringComparison.Ordinal ) != true )
                    continue;
                count ++;
                Assert.Equal( "TargetFramework=netstandard2.0", ( string? ) edge.Attribute( "SetTargetFramework" ) );
                Assert.Equal( "true", ( string? ) edge.Attribute( "SkipGetTargetFrameworkProperties" ) );
            }
        }
        Assert.True( count >= 4 );
    }

    // #644. Preserve the source-folder limit and generated accessor ownership.
    [ Fact ]
    public void SourceGroupsStayFocused()
    {
        var files = Files( "*.cs" ).Where( file => Path.GetRelativePath( Root, file ).Split( Path.DirectorySeparatorChar )[ 0 ] == "src" )
            .Where( file => !file.Split( Path.DirectorySeparatorChar ).Contains( "Assets" ) );
        foreach ( var group in files.GroupBy( Path.GetDirectoryName ) )
        {
            Assert.True( group.Count() <= 12, group.Key );
            Assert.DoesNotContain( group, file => file.EndsWith( "Text.g.cs", StringComparison.Ordinal ) );
        }
    }

    // #521. Both host and domain catalogs must produce typed accessors at compile time.
    [ Theory ]
    [ InlineData( "App", "UiText", "internal" ) ]
    [ InlineData( "PortableStorage", "StorageErrors", "public" ) ]
    public void CatalogsDeclareGeneratedAccess( string module, string name, string access )
    {
        var item = Assert.Single( Project( module ).Descendants( "AdditionalFiles" ), file => ( string? ) file.Attribute( "Include" ) == $"Localization/{name}.resx" );
        Assert.Equal( $"Vipl.BookProof.{module}.Localization", ( string? ) item.Attribute( "CatalogNamespace" ) );
        Assert.Equal( access, ( string? ) item.Attribute( "CatalogAccess" ) );
    }

    // #516. On restored desktops every native PDFium package and Skia binary must match its managed release.
    [ Fact ]
    public void NativePackagesUseTheSharedPdfiumVersion()
    {
        var version = SharedProperties.Descendants( "PdfiumVersion" ).Single().Value;
        Assert.NotEmpty( version );
        foreach ( var file in SourceProjects )
        {
            foreach ( var package in XElement.Load( file ).Descendants( "PackageReference" ) )
            {
                if ( ( ( string? ) package.Attribute( "Include" ) )?.StartsWith( "bblanchon.PDFium.", StringComparison.Ordinal ) == true )
                {
                    Assert.Equal( "$(PdfiumVersion)", ( string? ) package.Attribute( "Version" ) );
                }
            }
        }
    }

    // Verification run 2378, desktop (win-x86): "NU1605 Detected package downgrade: SkiaSharp from 4.159.0 to 4.151.1" through
    // the packed PdfEvidence module. A module is packed once for every runtime, and the runtime never gives a reference to a newer
    // Skia assembly an older one, so a module compiles against the lowest Skia release a head ships. A head is a project that
    // carries native Skia packages; it brings the release of its own runtime for all of them.
    [ Fact ]
    public void ModulesCompileAgainstTheLowestShippedSkiaRelease()
    {
        var properties = SharedProperties;
        var shipped = properties.Descendants( "SkiaSharpVersion" ).Select( version => Version.Parse( version.Value ) ).ToArray();
        Assert.NotEmpty( shipped );
        Assert.Equal( shipped.Min(), Version.Parse( properties.Descendants( "SkiaSharpApiVersion" ).Single().Value ) );

        var modules = 0;
        foreach ( var file in SourceProjects )
        {
            var skia = XElement.Load( file )
                .Descendants( "PackageReference" )
                .Where( package => ( string? ) package.Attribute( "Include" ) is { } name && ( name == "SkiaSharp" || name.StartsWith( NativeSkiaPrefix, StringComparison.Ordinal ) ) )
                .ToArray();
            var head = skia.Any( package => ( ( string ) package.Attribute( "Include" )! ).StartsWith( NativeSkiaPrefix, StringComparison.Ordinal ) );
            modules += head ? 0 : skia.Length;
            Assert.All( skia, package => Assert.Equal( head ? "$(SkiaSharpVersion)" : "$(SkiaSharpApiVersion)", ( string? ) package.Attribute( "Version" ) ) );
        }

        Assert.NotEqual( 0, modules );
    }

    // #516. A fresh source-only checkout has no desktop dependency graph to inspect.
    [ Fact ]
    public void NativeReleasesMatchTheDesktopRestore()
    {
        var version = SharedProperties.Descendants( "PdfiumVersion" ).Single().Value;
        var assets = Source( "App", "obj/project.assets.json" );
        if ( Environment.GetEnvironmentVariable( "GITHUB_ACTIONS" ) != "true" )
        {
            Assert.SkipUnless( File.Exists( assets ), "Restore the desktop host to inspect resolved native versions." );
        }
        var libraries = JsonElement.Parse( File.ReadAllBytes( assets ) ).GetProperty( "libraries" ).EnumerateObject().Select( item => item.Name.Split( '/' ) ).ToArray();
        var pdf = libraries.Where( item => item[ 0 ].StartsWith( "bblanchon.PDFium.", StringComparison.Ordinal ) ).ToArray();
        Assert.NotEmpty( pdf );
        Assert.All( pdf, item => Assert.Equal( version, item[ 1 ] ) );
        var skia = libraries.Where( item => item[ 0 ] == "SkiaSharp" || item[ 0 ].StartsWith( NativeSkiaPrefix, StringComparison.Ordinal ) );
        Assert.Single( skia.Select( item => string.Join( '.', item[ 1 ].Split( '.' ).Take( 2 ) ) ).Distinct() );
    }
}
