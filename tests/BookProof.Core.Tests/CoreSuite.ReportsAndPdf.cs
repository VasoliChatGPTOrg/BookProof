using System.Text.Json;
using Xunit;

namespace Vipl.BookProof.Tests;

public sealed partial class CoreSuite
{
    [ Fact( DisplayName = "PDF night colors persist as view preferences without changing book or PDF data and default off for older projects" ) ]
    public async Task NightColors()
    {
        var book = await Sample( "revision.epub" );
        var bytes = new byte[] { 1, 2, 3 };
        var project = new ReviewProject
        {
            After = book,
            PdfContent = [ .. bytes ]
        };
        project.Workspace.PdfView.NightColors = true;
        var original = book.Resources.ToDictionary( r => r.Key, r => r.Value.ToArray() );
        var path = Path.Combine( Path.GetTempPath(), "pdf-night-" + Guid.NewGuid() + ".bookproof" );
        try
        {
            await project.SaveAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            var loaded = await ReviewProject.LoadAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            Assert.True( loaded.Workspace.PdfView.NightColors
                && loaded.PdfContent.SequenceEqual( bytes )
                && original.All( r => loaded.After!.Resources[ r.Key ].SequenceEqual( r.Value ) ) );
        }
        finally
        {
            File.Delete( path );
        }

        Assert.False( WorkspaceState.Restore( project.Workspace, null, book, false ).PdfView.NightColors );
        var legacy = JsonSerializer.Deserialize( "{\"Version\":1,\"PdfView\":{\"Zoom\":1}}", WorkspaceJson );
        Assert.False( WorkspaceState.Restore( legacy, null, book, true ).PdfView.NightColors );
    }

    [ Fact( DisplayName = "EPUB 3 rules report package version and missing navigation with an OPF location" ) ]
    public async Task CheckEpub3Ruleset()
    {
        var session = await SourceSession();
        var book = session.Project.After!;
        var packagePath = book.PackagePath!;
        var profile = ValidationProfile.FromJson( new ValidationProfile
        {
            Ruleset = EpubRuleset.Epub3
        }.ToJson() );
        Assert.Equal( EpubRuleset.Epub3, profile.Ruleset );
        Assert.DoesNotContain( Inspector.Inspect( book, profile, cancellationToken: TestContext.Current.CancellationToken ), issue => issue.Name is "EPUB package version" or "EPUB navigation" );
        var package = XDocument.Parse( Book.Decode( book.Resources[ packagePath ] ) );
        package.Root!.SetAttributeValue( "version", "2.0" );
        foreach ( var item in package.Descendants().Where( element => element.Name.LocalName == "item" ) )
        {
            item.Attribute( "properties" )?.Remove();
        }

        book.Resources[ packagePath ] = [ .. Encoding.UTF8.GetBytes( package.ToString() ) ];
        var issues = Inspector.Inspect( book, profile, cancellationToken: TestContext.Current.CancellationToken ).Where( issue => issue.Source?.Path == packagePath ).ToArray();
        Assert.Contains( issues, issue => issue.Value.Contains( "3.0", StringComparison.Ordinal ) && issue.Value.Contains( "2.0", StringComparison.Ordinal ) );
        Assert.Contains( issues, issue => issue.Value.Contains( "nav property", StringComparison.Ordinal ) );
    }

    [ Fact( DisplayName = "EPUB 2 rules check the spine NCX mapping and flag incompatible XHTML" ) ]
    public async Task CheckEpub2Ruleset()
    {
        var session = await SourceSession();
        var book = session.Project.After!;
        var profile = new ValidationProfile
        {
            Ruleset = EpubRuleset.Epub2
        };
        var wrong = Inspector.Inspect( book, profile, cancellationToken: TestContext.Current.CancellationToken );
        Assert.Contains( wrong, issue => issue.Source?.Path == book.PackagePath && issue.Name == "EPUB package version" );
        Assert.Contains( wrong, issue => issue.Source?.Path == book.PackagePath && issue.Name == "EPUB navigation" );
        Assert.Contains( wrong, issue => issue.Source?.Path == "nav.xhtml" && issue.Name == "EPUB content compatibility" );
        var path = book.PackagePath!;
        var package = XDocument.Parse( Book.Decode( book.Resources[ path ] ) );
        var opf = package.Root!.Name.Namespace;
        package.Root.SetAttributeValue( "version", "2.0" );
        package.Root.Element( opf + "spine" )!.SetAttributeValue( "toc", "ncx" );
        package.Root.Element( opf + "manifest" )!.Add( new XElement( opf + "item", new XAttribute( "id", "ncx" ), new XAttribute( "href", "toc.ncx" ), new XAttribute( "media-type", "application/x-dtbncx+xml" ) ) );
        book.Resources[ path ] = [ .. Encoding.UTF8.GetBytes( package.ToString() ) ];
        const string ncx = "toc.ncx";
        book.Resources[ ncx ] = [ .. "<ncx xmlns='http://www.daisy.org/z3986/2005/ncx/'><navMap><navPoint id='a'><content src='book.xhtml'/></navPoint></navMap></ncx>"u8 ];
        Assert.DoesNotContain( Inspector.Inspect( book, profile, cancellationToken: TestContext.Current.CancellationToken ), issue => issue.Name is "EPUB package version" or "EPUB navigation" );
    }
}
