using System.Text.Json;

namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task ReportsAndPdf()
    {
        await Test( "EPUB 2 rules check the spine NCX mapping and flag incompatible XHTML", CheckEpub2Ruleset );
        await Test( "EPUB 3 rules report package version and missing navigation with an OPF location", CheckEpub3Ruleset );
        await Test( "PDF night colors persist as view preferences without changing book or PDF data and default off for older projects",
            async () =>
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
                    await project.SaveAsync( path );
                    var loaded = await ReviewProject.LoadAsync( path );
                    Check( loaded.Workspace.PdfView.NightColors && loaded.PdfContent.SequenceEqual( bytes ) && original.All( r => loaded.After!.Resources[ r.Key ].SequenceEqual( r.Value ) ) );
                }
                finally
                {
                    File.Delete( path );
                }
                Check( !WorkspaceState.Restore( project.Workspace, null, book, false ).PdfView.NightColors );
                var legacy = JsonSerializer.Deserialize( "{\"Version\":1,\"PdfView\":{\"Zoom\":1}}", WorkspaceJson );
                Check( !WorkspaceState.Restore( legacy, null, book, true ).PdfView.NightColors );
            } );
    }

    private static async Task CheckEpub3Ruleset()
    {
        var session = await SourceSession();
        var book = session.Project.After!;
        var packagePath = book.PackagePath!;
        var profile = ValidationProfile.FromJson( new ValidationProfile
        {
            Ruleset = EpubRuleset.Epub3
        }.ToJson() );
        Check( profile.Ruleset == EpubRuleset.Epub3 );
        Check( !Inspector.Inspect( book, profile ).Any( issue => issue.Name is "EPUB package version" or "EPUB navigation" ) );
        var package = XDocument.Parse( Book.Decode( book.Resources[ packagePath ] ) );
        package.Root!.SetAttributeValue( "version", "2.0" );
        foreach ( var item in package.Descendants().Where( element => element.Name.LocalName == "item" ) )
        {
            item.Attribute( "properties" )?.Remove();
        }
        book.Resources[ packagePath ] = [ .. Encoding.UTF8.GetBytes( package.ToString() ) ];
        var issues = Inspector.Inspect( book, profile ).Where( issue => issue.Source?.Path == packagePath ).ToArray();
        Check( issues.Any( issue => issue.Value.Contains( "3.0", StringComparison.Ordinal ) && issue.Value.Contains( "2.0", StringComparison.Ordinal ) ) );
        Check( issues.Any( issue => issue.Value.Contains( "nav property", StringComparison.Ordinal ) ) );
    }

    private static async Task CheckEpub2Ruleset()
    {
        var session = await SourceSession();
        var book = session.Project.After!;
        var profile = new ValidationProfile
        {
            Ruleset = EpubRuleset.Epub2
        };
        var wrong = Inspector.Inspect( book, profile );
        Check( wrong.Any( issue => issue.Source?.Path == book.PackagePath && issue.Name == "EPUB package version" ) );
        Check( wrong.Any( issue => issue.Source?.Path == book.PackagePath && issue.Name == "EPUB navigation" ) );
        Check( wrong.Any( issue => issue.Source?.Path == "nav.xhtml" && issue.Name == "EPUB content compatibility" ) );
        var path = book.PackagePath!;
        var package = XDocument.Parse( Book.Decode( book.Resources[ path ] ) );
        var opf = package.Root!.Name.Namespace;
        package.Root.SetAttributeValue( "version", "2.0" );
        package.Root.Element( opf + "spine" )!.SetAttributeValue( "toc", "ncx" );
        package.Root.Element( opf + "manifest" )!.Add( new XElement( opf + "item",
            new XAttribute( "id", "ncx" ), new XAttribute( "href", "toc.ncx" ), new XAttribute( "media-type", "application/x-dtbncx+xml" ) ) );
        book.Resources[ path ] = [ .. Encoding.UTF8.GetBytes( package.ToString() ) ];
        const string ncx = "toc.ncx";
        book.Resources[ ncx ] = [ .. "<ncx xmlns='http://www.daisy.org/z3986/2005/ncx/'><navMap><navPoint id='a'><content src='book.xhtml'/></navPoint></navMap></ncx>"u8 ];
        Check( !Inspector.Inspect( book, profile ).Any( issue => issue.Name is "EPUB package version" or "EPUB navigation" ) );
    }
}
