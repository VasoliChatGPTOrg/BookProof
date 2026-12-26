using System.Text.Json;
using System.Xml.Linq;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;
using static Vipl.BookProof.Build.Tests.Repository;

namespace Vipl.BookProof.Build.Tests;

// #522 and #667. Preserve fork pinning, build isolation and shipped notices from tests/ci/test_print_engine.py.
public sealed class PrintEngineTests
{
    private const string Fork = "external/PeachPDF";
    private const string License = "PEACHPDF-LICENSE.txt";
    private const string Notices = "PEACHPDF-THIRD-PARTY-LICENSES.md";

    private static XElement Project( string name ) => XElement.Load( Source( name, $"BookProof.{name}.csproj" ) );

    [ Fact ]
    public async Task GitPinsTheBookProofFork()
    {
        Assert.Equal( Fork, await Config( "path" ) );
        Assert.Equal( "https://github.com/VasoliChatGPTOrg/PeachPDF.git", await Config( "url" ) );
        Assert.Equal( "bookproof", await Config( "branch" ) );
        var entry = await RunAsync( Root, 0, "git", "ls-files", "--stage", "--", Fork );
        Assert.Matches( @"^160000 [0-9a-f]{40} 0\texternal/PeachPDF$", entry.TrimEnd() );
        return;

        static async Task<string> Config( string field ) =>
            ( await RunAsync( Root, 0, "git", "config", "--file", ".gitmodules", "--get", $"submodule.{Fork}.{field}" ) ).TrimEnd();
    }

    [ Fact ]
    public void ForkRetainsItsOwnBuildAndAnalyzerPolicy()
    {
        Assert.Equal( "root = true", File.ReadAllText( Path.Combine( Root, "external", ".editorconfig" ) ).Trim() );
        var source = Path.Combine( Root, Fork, "src" );
        Assert.SkipUnless( Directory.Exists( source ), "Check out the PeachPDF submodule first." );
        Assert.True( File.Exists( Path.Combine( source, "Directory.Build.props" ) ) );
        Assert.True( File.Exists( Path.Combine( source, "Directory.Packages.props" ) ) );
    }

    // #649, #658, #663, #678 and #684. Print uses headless domains and consumes Generators as an analyzer only.
    [ Fact ]
    public void PrintKeepsTheForkAndHeadlessDependenciesIsolated()
    {
        var project = Project( "Print" );
        var references = project.Descendants( "BookProofModuleReference" ).ToList();
        var analyzer = Assert.Single( references, item => ( string? ) item.Attribute( "OutputItemType" ) == "Analyzer" );
        Assert.Equal( "BookProof.Module.Generators", analyzer.Attribute( "Include" )?.Value );
        Assert.Equal( "analyzers", analyzer.Attribute( "IncludeAssets" )?.Value );
        Assert.Equal( "all", analyzer.Attribute( "PrivateAssets" )?.Value );
        Assert.Equal( "false", analyzer.Attribute( "ReferenceOutputAssembly" )?.Value );
        references.Remove( analyzer );
        string[] names = [ "BookModel", "Markup", "Projection", "SourceModel", "Core", "DocumentModel", "EpubNavigation", "PrintModel", "Preparation", "Notes" ];
        Assert.Equal( names.Select( name => $"BookProof.Module.{name}" ), references.Select( item => item.Attribute( "Include" )?.Value ) );
        Assert.Equal( names.Select( name => $"../BookProof.{name}/BookProof.{name}.csproj" ), references.Select( item => item.Attribute( "ProjectPath" )?.Value ) );

        var projects = project.Descendants( "ProjectReference" ).ToList();
        Assert.NotEmpty( projects.Attributes( "Include" ) );
        foreach ( var paths in projects.Select( item => item.Attribute( "Include" ) ?? item.Attribute( "Update" ) ) )
        {
            Assert.NotNull( paths );
            foreach ( var path in paths.Value.Split( ';' ) )
            {
                Assert.StartsWith( $"../../{Fork}/src/", path );
                Assert.DoesNotContain( "Avalonia", path );
            }
        }
        var group = Assert.Single( project.Elements( "ItemGroup" ), item => item.Element( "PackageReference" ) is not null );
        Assert.Equal( "'$(BookProofBuildingModule)' == 'BookProof.Module.Print'", group.Attribute( "Condition" )?.Value );
        Assert.Equal( [ "MimeKit.Core", "PeachImage", "System.Security.Cryptography.Pkcs" ],
            project.Descendants( "PackageReference" ).Select( item => item.Attribute( "Include" )?.Value ).Order( StringComparer.Ordinal ) );
    }

    // #675, #567. In run 2464 the package's runtime-async binaries displaced the browser builds during copy.
    [ Fact ]
    public async Task BrowserKeepsPrintAndDataButDropsDesktopForkBinaries()
    {
        var target = Project( "Browser" ).Elements( "Target" ).Single( item => ( string? ) item.Attribute( "Name" ) == "DropPackagedRuntimeAsyncFork" );
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var file = Path.Combine( directory.FullName, "browser.proj" );
            await File.WriteAllTextAsync( file, $"""
                <Project>
                  <ItemGroup>
                    <RuntimeCopyLocalItems Include="BookProof.Print.dll;PeachBrackets.dll;PeachDrawing.PDF.dll;PeachDrawing.Text.Data.dll" NuGetPackageId="BookProof.Module.Print" />
                    <RuntimeCopyLocalItems Include="PeachImage.dll" NuGetPackageId="PeachImage" />
                    <ResolvedCompileFileDefinitions Include="@(RuntimeCopyLocalItems)" />
                  </ItemGroup>
                  <Target Name="ResolvePackageAssets" />
                  {target}
                </Project>
                """, TestContext.Current.CancellationToken );
            var output = await RunAsync( Root, 0, "dotnet", "msbuild", file, "-nologo", "-t:ResolvePackageAssets",
                "-p:BookProofUsePrebuiltModules=true", "-getItem:RuntimeCopyLocalItems,ResolvedCompileFileDefinitions" );
            var items = JsonElement.Parse( output ).GetProperty( "Items" );
            foreach ( var group in new[] { "RuntimeCopyLocalItems", "ResolvedCompileFileDefinitions" } )
            {
                Assert.Equal( [ "BookProof.Print.dll", "PeachDrawing.Text.Data.dll", "PeachImage.dll" ],
                    items.GetProperty( group ).EnumerateArray().Select( item => item.GetProperty( "Identity" ).GetString() ) );
            }
        }
        finally
        {
            directory.Delete( true );
        }
    }

    // #663. Evaluate the fork's conditional package pins for the target that the Print module actually builds.
    [ Fact ]
    public async Task PrintResolvesTheSameVersionsAsTheFork()
    {
        var project = Project( "Print" );
        var target = project.Descendants( "TargetFramework" ).Single().Value;
        var output = await RunAsync( Root, 0, "dotnet", "msbuild", $"{Fork}/src/Directory.Packages.props", "-nologo",
            $"-p:TargetFramework={target}", "-getItem:PackageVersion" );
        var pins = JsonElement.Parse( output ).GetProperty( "Items" ).GetProperty( "PackageVersion" ).EnumerateArray()
            .ToDictionary( item => item.GetProperty( "Identity" ).GetString()!, item => item.GetProperty( "Version" ).GetString() );
        foreach ( var package in project.Descendants( "PackageReference" ) )
        {
            Assert.Equal( pins[ package.Attribute( "Include" )!.Value ], package.Attribute( "Version" )?.Value );
        }
    }

    // #663. The verifier requires only the declared assets. A Print package without PeachDrawing.Core.dll or without the
    // fork's license passed it, and the package carried the text catalogs of the module among its notices.
    [ Fact ]
    public async Task PrintPackageDeclaresEveryEngineAssemblyAndNotice()
    {
        var items = await ItemsAsync( "Print", "PeachNotice", "-p:BookProofBuildingModule=BookProof.Module.Print" );
        var notices = items.GetProperty( "PeachNotice" ).EnumerateArray()
            .Select( item => $"notices/{item.GetProperty( "LogicalName" ).GetString()}/{Path.GetFileName( item.GetProperty( "Identity" ).GetString() )}" )
            .ToArray();
        Assert.NotEmpty( notices );
        var engine = Path.Combine( Root, Fork );
        Assert.SkipUnless( Directory.Exists( Path.Combine( engine, "src" ) ), "Check out the PeachPDF submodule first." );
        var projects = new HashSet<string>( StringComparer.Ordinal );
        Follow( Source( "Print", "BookProof.Print.csproj" ) );

        using var registry = OpenModuleRegistry();
        var module = registry.RootElement.GetProperty( "modules" ).EnumerateArray().Single( item => item.GetProperty( "id" ).GetString() == "BookProof.Module.Print" );
        var declared = module.GetProperty( "assets" ).EnumerateArray().Select( item => item.GetString()! ).Where( path => !path.Contains( "BookProof.Print.", StringComparison.Ordinal ) );
        Assert.Equal( projects.Select( path => $"lib/net11.0/{Path.GetFileNameWithoutExtension( path )}.dll" ).Concat( notices ).Order( StringComparer.Ordinal ),
            declared.Order( StringComparer.Ordinal ) );
        return;

        void Follow( string project )
        {
            var references = XElement.Load( project ).Descendants( "ProjectReference" )
                .Where( item => ( string? ) item.Attribute( "ReferenceOutputAssembly" ) != "false" )
                .Select( item => ( string? ) item.Attribute( "Include" ) )
                .OfType<string>();
            foreach ( var reference in references )
            {
                var path = Path.GetFullPath( Path.Combine( Path.GetDirectoryName( project )!, reference.Replace( '\\', '/' ) ) );
                if ( projects.Add( path ) )
                {
                    Follow( path );
                }
            }
        }
    }

    [ Fact ]
    public void BothHeadsAndDistributionPackagesCarryTheNotices()
    {
        const string import = "../BookProof.Print/PeachPDF.Notices.props";
        var desktop = Project( "App" );
        Assert.Contains( desktop.Descendants( "BookProofModuleReference" ), item => item.Attribute( "Include" )?.Value == "BookProof.Module.Print" );
        Assert.DoesNotContain( desktop.Descendants( "Import" ), item => item.Attribute( "Project" )?.Value == import );
        Assert.Contains( Project( "SingleView" ).Descendants( "Import" ), item => item.Attribute( "Project" )?.Value == import );
        Assert.Contains( Project( "Print" ).Descendants( "Import" ), item => item.Attribute( "Project" )?.Value == "PeachPDF.Notices.props" && item.Attribute( "Condition" ) is null );
        var names = Assert.Single( Parse( "App", "Startup/BundledAssets.cs" ).DescendantNodes().OfType<VariableDeclaratorSyntax>(),
            variable => variable.Identifier.ValueText == "LicenseNames" );
        var declared = names.Initializer!.DescendantNodes().OfType<LiteralExpressionSyntax>().Select( literal => literal.Token.ValueText ).ToArray();
        Assert.Contains( License, declared );
        Assert.Contains( Notices, declared );
    }

    [ Fact ]
    public void NoticePartsBelongToThePinnedFork()
    {
        var props = XElement.Load( Source( "Print", "PeachPDF.Notices.props" ) );
        var root = props.Descendants( "PeachPdfRoot" ).Single().Value.Replace( "$(MSBuildThisFileDirectory)", "", StringComparison.Ordinal );
        var files = props.Descendants( "EmbeddedResource" ).ToLookup(
            item => item.Attribute( "LogicalName" )!.Value.Split( '#' )[ 0 ],
            item => Path.GetFullPath( Source( "Print", item.Attribute( "Include" )!.Value.Replace( "$(PeachPdfRoot)", root, StringComparison.Ordinal ) ) ) );
        const string prefix = "BookProof.Bundled.";
        Assert.Equal( [ prefix + License, prefix + Notices ], files.Select( group => group.Key ).Order( StringComparer.Ordinal ) );
        var directory = Path.GetFullPath( Path.Combine( Root, Fork ) ) + Path.DirectorySeparatorChar;
        Assert.All( files.SelectMany( group => group ), file => Assert.StartsWith( directory, file ) );
        Assert.SkipUnless( File.Exists( Path.Combine( directory, "LICENSE" ) ), "Check out the PeachPDF submodule first." );
        Assert.Contains( "Justin Haygood", File.ReadAllText( Assert.Single( files[ prefix + License ] ) ) );
        var thirdParty = string.Join( "\n", files[ prefix + Notices ].Select( File.ReadAllText ) );
        foreach ( var name in new[] { "PdfSharpCore", "ExCSS", "FreeType", "Hyphenation patterns" } )
        {
            Assert.Contains( name, thirdParty );
        }
    }
}
