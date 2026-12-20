using Xunit;

namespace Vipl.BookProof.Projects.Tests;

public sealed partial class ProjectSuite
{
    [ Fact( DisplayName = "Broken references, missing backlinks and orphan notes are reported" ) ]
    public async Task BrokenReferences()
    {
        var a = await Html( "<p><a epub:type='noteref' href='#absent'>1</a></p>" + FootnoteMarkup );
        var rows = Inspector.Inspect( a, new ValidationProfile(), cancellationToken: TestContext.Current.CancellationToken );
        Assert.Contains( rows, x => x.Name == "Broken footnote reference" );
        Assert.Contains( rows, x => x.Name == "Unreferenced footnote" );
        var b = await Html( NoteReferenceMarkup + FootnoteMarkup.Replace( "href='#r1'", "href='#elsewhere'" ) );
        Assert.Contains( Inspector.Inspect( b, new ValidationProfile(), cancellationToken: TestContext.Current.CancellationToken ), x => x.Name == "Missing footnote backlink" );
    }

    [ Fact( DisplayName = "Footnotes retain source page mapping" ) ]
    public async Task RetainFootnotes()
    {
        var a = await Html( "<p><a id='p5' role='doc-pagebreak' aria-label='5'></a>Text" + NoteReferenceMarkup + ".</p>" + FootnoteMarkup );
        var p = TextProjection.Build( a, new CompareOptions( Scope: TextScope.Footnotes ), cancellationToken: TestContext.Current.CancellationToken );
        Assert.Equal( "5", p.PageAt( 1 )?.Label );
    }

    [ Fact( DisplayName = "Declared legacy encodings are decoded without mojibake" ) ]
    public async Task LegacyEncoding()
    {
        Encoding.RegisterProvider( CodePagesEncodingProvider.Instance );
        var bytes = Encoding.GetEncoding( 1250 ).GetBytes( "<html><head><meta charset='windows-1250'></head><body><p>č ć š ž đ</p></body></html>" );
        var b = await Book.LoadBytesAsync( "old.html", bytes, ct: TestContext.Current.CancellationToken );
        Assert.Contains( "č ć š ž đ", DefaultProjection( b ).Text );
    }

    [ Fact( DisplayName = "HTML linked stylesheet survives a portable project" ) ]
    public async Task LinkedStyle()
    {
        var dir = Path.Combine( Path.GetTempPath(), Guid.NewGuid().ToString( "N" ) );
        Directory.CreateDirectory( dir );
        try
        {
            await File.WriteAllTextAsync( Path.Combine( dir, "test.html" ), "<html><head><link rel='stylesheet' href='style.css'></head><body><p class='gone'>hidden</p><p>visible</p></body></html>", cancellationToken: TestContext.Current.CancellationToken );
            await File.WriteAllTextAsync( Path.Combine( dir, "style.css" ), ".gone{display:none}", cancellationToken: TestContext.Current.CancellationToken );
            var b = await Book.LoadAsync( Path.Combine( dir, "test.html" ), ct: TestContext.Current.CancellationToken );
            var project = new ReviewProject
            {
                Before = b
            };
            var path = Path.Combine( dir, "test.bookproof" );
            var restored = await ReopenAtAsync( project, path, TestContext.Current.CancellationToken );
            Assert.True( restored.Before!.Resources.ContainsKey( "style.css" ) );
            Assert.DoesNotContain( "hidden", DefaultProjection( restored.Before ).Text );
        }
        finally
        {
            Directory.Delete( dir, true );
        }
    }
}
