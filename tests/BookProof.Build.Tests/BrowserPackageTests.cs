using System.IO.Compression;
using System.Xml.Linq;
using Xunit;

namespace Vipl.BookProof.Build.Tests;

public sealed class BrowserPackageTests
{
    // #522, #667 and #673. Run the production archive target on a small publish tree including stale and compressed files.
    [ Fact ]
    public async Task SiteArchiveIncludesSourceAndNoticesAtItsRoot()
    {
        var fork = Path.Combine( Repository.Root, "external", "PeachPDF" );
        Assert.SkipUnless( File.Exists( Path.Combine( fork, "LICENSE" ) ), "Check out the PeachPDF submodule first." );
        var output = Directory.CreateTempSubdirectory( "browser-package-" );
        try
        {
            var web = output.CreateSubdirectory( "publish/wwwroot" );
            var framework = web.CreateSubdirectory( "_framework" );
            await File.WriteAllTextAsync( Path.Combine( web.FullName, "index.html" ), "index", TestContext.Current.CancellationToken );
            foreach ( var suffix in new[] { "", ".gz", ".br" } )
            {
                await File.WriteAllTextAsync( Path.Combine( framework.FullName, "app.wasm" + suffix ), "module", TestContext.Current.CancellationToken );
            }
            await File.WriteAllTextAsync( Path.Combine( output.CreateSubdirectory( "site" ).FullName, "stale" ), "old", TestContext.Current.CancellationToken );
            await Repository.RunAsync( Repository.Root, 0, "dotnet", "msbuild", "build/Browser.proj", "-nologo",
                "-p:BrowserOutput=" + output.FullName, "-p:BuildVersion=0.3.0.12", "-p:SourceCommit=abc123" );
            await using var archive = await ZipFile.OpenReadAsync( Path.Combine( output.FullName, "BookProof-0.3.0.12-browser.zip" ), TestContext.Current.CancellationToken );
            Assert.Equal( [ ".nojekyll", "LICENSE.txt", "PEACHPDF-LICENSE.txt", "PEACHPDF-THIRD-PARTY-LICENSES.md",
                "SOURCE.txt", "THIRD-PARTY-NOTICES.md", "_framework/app.wasm", "index.html" ],
                archive.Entries.Select( entry => entry.FullName ).Order( StringComparer.Ordinal ) );
            Assert.Equal( "module", Read( archive, "_framework/app.wasm" ) );
            Assert.Contains( "https://github.com/VasoliChatGPTOrg/BookProof/tree/abc123", Read( archive, "SOURCE.txt" ) );
            Assert.Equal( await File.ReadAllTextAsync( Path.Combine( fork, "LICENSE" ), TestContext.Current.CancellationToken ), Read( archive, "PEACHPDF-LICENSE.txt" ) );
            var parts = XDocument.Load( Repository.Source( "Print", "PeachPDF.Notices.props" ) ).Descendants( "EmbeddedResource" )
                .Where( item => item.Attribute( "LogicalName" )!.Value.Contains( '#' ) )
                .OrderBy( item => item.Attribute( "LogicalName" )!.Value, StringComparer.Ordinal )
                .Select( item => File.ReadAllText( Path.Combine( fork, item.Attribute( "Include" )!.Value[ "$(PeachPdfRoot)".Length .. ] ) ).Trim() );
            Assert.Equal( string.Join( "\n\n", parts ), Read( archive, "PEACHPDF-THIRD-PARTY-LICENSES.md" ).TrimEnd() );
        }
        finally
        {
            output.Delete( true );
        }
    }

    private static string Read( ZipArchive archive, string path )
    {
        using var stream = archive.GetEntry( path )!.Open();
        using var reader = new StreamReader( stream );
        return reader.ReadToEnd();
    }
}
