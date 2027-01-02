using Xunit;

namespace Vipl.BookProof.BookModel.Tests;

/// <summary>
/// #736 ("Allow two UTF-8 texts or linked sources", "Reject editing of references and preserve their bytes"): a text without markup can be compared,
/// and its file is never changed by it.
/// </summary>
public sealed partial class BookSuite
{
    private static readonly DateTimeOffset PackingTime = new( 2027, 1, 2, 9, 30, 0, TimeSpan.FromHours( 1 ) );

    [ Theory( DisplayName = "A UTF-8 text reads as paragraphs, whichever way it separates them" ) ]
    [ InlineData( "First line\r\nsecond line\r\n\r\n \r\nNext & <last>\r\n", "First line\nsecond line|Next & <last>" ) ]
    [ InlineData( "One\nTwo\n\fThree", "One|Two|Three" ) ]
    [ InlineData( "One\ntwo\n\nThree\f\nFour\nfive\f", "One\ntwo|Three|Four\nfive" ) ]
    [ InlineData( "\uFEFFШта је 📖\u0000\u000B?", "Шта је 📖?" ) ]
    [ InlineData( " \n\f\n", "" ) ]
    public async Task PlainTextParagraphs( string text, string expected )
    {
        var bytes = Encoding.UTF8.GetBytes( text );
        var book = await Book.LoadBytesAsync( "scan.txt", bytes, ct: TestContext.Current.CancellationToken );
        var document = Assert.Single( book.Documents );
        Assert.Equal( expected, string.Join( '|', document.Dom.QuerySelectorAll( HtmlTags.Paragraph ).Select( paragraph => paragraph.TextContent ) ) );
        Assert.Equal( ( "scan.xhtml", "scan", false ), ( document.Path, book.Title, book.IsEpub ) );
        Assert.Equal( HtmlTags.Html, XDocument.Parse( document.Serialize() ).Root!.Name.LocalName );
        Assert.Equal( bytes, await book.ExportBytesAsync( TestContext.Current.CancellationToken ) );
        var restored = await BookSnapshot.Capture( book, TestContext.Current.CancellationToken ).RestoreAsync( TestContext.Current.CancellationToken );
        Assert.Equal( bytes, await restored.ExportBytesAsync( TestContext.Current.CancellationToken ) );
    }

    // A guess at another encoding could change letters without a word, so the message names the file and nothing is read.
    [ Fact( DisplayName = "A text that is not UTF-8 is refused by name" ) ]
    public async Task PlainTextInAnotherEncoding()
    {
        var refusal = await Assert.ThrowsAsync<InvalidDataException>( () => Book.LoadBytesAsync( "stari.txt", [ 0x9A, 0xF0, 0xE8 ], ct: TestContext.Current.CancellationToken ) );
        Assert.Contains( "stari.txt", refusal.Message, StringComparison.Ordinal );
        Assert.IsType<DecoderFallbackException>( refusal.InnerException );
    }

    // The working text is an EPUB by its own rule (EditingSession.SetBook), so a text that is to be one becomes a new book with the files it shows.
    [ Fact( DisplayName = "An HTML file with its picture and style becomes a whole EPUB, and its links to itself still lead there" ) ]
    public async Task HtmlAsWorkingText()
    {
        var token = TestContext.Current.CancellationToken;
        var folder = Directory.CreateTempSubdirectory( "bookproof-text-" );
        try
        {
            const string html = "<html lang='sr'><head><meta charset='utf-8'><link rel='stylesheet' href='style.css'></head><body><p id='a'>Текст<br>\u00A0<a href='my%20scan.html#a'>горе</a> <a href='#a'>a</a> <a href='other.html#a'>o</a></p><img src='pics/a b.png'></body></html>";
            var path = Path.Combine( folder.FullName, "my scan.html" );
            Directory.CreateDirectory( Path.Combine( folder.FullName, "pics" ) );
            await File.WriteAllTextAsync( path, html, token );
            await File.WriteAllTextAsync( Path.Combine( folder.FullName, "style.css" ), "p { color: red }", token );
            await File.WriteAllBytesAsync( Path.Combine( folder.FullName, "pics", "a b.png" ), [ 1, 2, 3 ], token );
            var source = await Book.LoadAsync( path, token );

            var packed = await WorkingText.AsEpubAsync( source, PackingTime, token );

            Assert.Equal( ( "my scan.epub", true, "my scan", path ), ( packed.Name, packed.IsEpub, packed.Title, packed.SourcePath ) );
            Assert.Empty( packed.ImportWarnings );
            var document = Assert.Single( packed.Documents );
            Assert.Equal( HtmlTags.Html, XDocument.Parse( document.Serialize() ).Root!.Name.LocalName );
            Assert.Equal( [ "#a", "#a", "other.html#a" ], document.Dom.QuerySelectorAll( HtmlGrammar.LocalLinks ).Select( link => link.GetAttribute( MarkupAttributes.Href ) ) );
            Assert.Equal( [ 1, 2, 3 ], packed.Resources[ "pics/a b.png" ] );
            Assert.Contains( "red", Assert.Single( document.Dom.QuerySelectorAll( HtmlTags.Style ) ).TextContent, StringComparison.Ordinal );
            var package = PackageDocument.Read( packed );
            Assert.Equal( [ "nav", "", "", "" ], Items( package, MarkupAttributes.Properties ).OrderDescending( StringComparer.Ordinal ) );
            Assert.Equal( [ "image/png", "text/css", EpubFormat.Xhtml, EpubFormat.Xhtml ], Items( package, MarkupAttributes.MediaType ).Order( StringComparer.Ordinal ).OrderBy( type => type == EpubFormat.Xhtml ) );
            Assert.Contains( packed.Metadata, item => item is { Name: EpubElements.Language, Value: "sr" } );
            Assert.Contains( packed.Metadata, item => item.Value == "2027-01-02T08:30:00Z" );
            Assert.Equal( html, await File.ReadAllTextAsync( path, token ) );
            Assert.Same( packed, await WorkingText.AsEpubAsync( packed, PackingTime, token ) );
        }
        finally
        {
            folder.Delete( true );
        }

        return;

        static IEnumerable<string> Items( XDocument package, string attribute ) =>
            EpubFormat.PackageChildren( package, EpubElements.Manifest ).Select( item => ( string? ) item.Attribute( attribute ) ?? "" );
    }

    // A standalone text may carry the names that the new package needs for its own files, and content that its manifest has to state.
    [ Fact( DisplayName = "The files of a new EPUB take free names and state formulas, drawings and scripts" ) ]
    public async Task WorkingTextNames()
    {
        var token = TestContext.Current.CancellationToken;
        const string html = "<html><head><title> </title><script>a < b</script></head><body><math><mi>x</mi></math><svg></svg><img src='https://example.org/a.png'></body></html>";
        var source = await Book.LoadBytesAsync( "nav.html", Encoding.UTF8.GetBytes( html ), ct: token );
        source.Resources.Add( "nav.xhtml", [ 1 ] );
        source.Resources.Add( "package.opf", [ 2 ] );

        var packed = await WorkingText.AsEpubAsync( source, PackingTime, token );

        Assert.Equal( ( "nav2.xhtml", "package2.opf", "nav" ), ( Assert.Single( packed.Documents ).Path, packed.PackagePath, packed.Title ) );
        Assert.Equal( ( 1, 2 ), ( Assert.Single( packed.Resources[ "nav.xhtml" ] ), Assert.Single( packed.Resources[ "package.opf" ] ) ) );
        Assert.Contains( "nav3.xhtml", packed.Resources.Keys );
        Assert.Equal( "mathml svg scripted remote-resources",
            ( string? ) EpubFormat.PackageChildren( PackageDocument.Read( packed ), EpubElements.Manifest ).First().Attribute( MarkupAttributes.Properties ) );
        Assert.Contains( packed.Metadata, item => item is { Name: EpubElements.Language, Value: "und" } );
        Assert.Equal( HtmlTags.Html, XDocument.Parse( packed.Documents[ 0 ].Serialize() ).Root!.Name.LocalName );
    }
}
