using Vipl.BookProof.BookModel.Localization;
using Vipl.BookProof.Core.Localization;
using Xunit;

namespace Vipl.BookProof.BookModel.Tests;

// Stabilization of December 2026, "books as they really are": an EPUB as common producers write it opens right or is refused with a message
// that says which file is wrong and why, and nothing is dropped without a word. The cases were found with books of Ubuntu packages, npm and
// PyPI and compared with EPUBCheck 5.4.0.
public sealed partial class BookSuite
{
    private const string PackagePath = "EPUB/package.opf";
    private const string ChapterPath = "EPUB/c.xhtml";
    private const string ChapterItem = "<item id='c' href='c.xhtml' media-type='application/xhtml+xml'/>";

    private static string Package( string items = "", string spine = "<itemref idref='c'/>" ) =>
        $"<package xmlns='http://www.idpf.org/2007/opf' version='3.0'><metadata/><manifest>{ChapterItem}{items}</manifest><spine>{spine}</spine></package>";

    private static string Xhtml( string body, string head = "" ) => $"<html xmlns='http://www.w3.org/1999/xhtml'><head><title>T</title>{head}</head><body>{body}</body></html>";

    private static async Task<Book> ProducedAsync( string chapter, string? package = null, params ( string Path, byte[] Content )[] files ) =>
        await ProducedAsync( Encoding.UTF8.GetBytes( chapter ), package, files );

    private static async Task<Book> ProducedAsync( byte[] chapter, string? package = null, params ( string Path, byte[] Content )[] files )
    {
        ( string, byte[], uint? )[] entries =
        [
            ( EpubFormat.ContainerPath, Encoding.UTF8.GetBytes( $"<container><rootfiles><rootfile full-path='{PackagePath}'/></rootfiles></container>" ), null ),
            ( PackagePath, Encoding.UTF8.GetBytes( package ?? Package() ), null ),
            ( ChapterPath, chapter, null )
        ];
        var given = files.Select( file => ( file.Path, file.Content, ( uint? ) null ) ).ToArray();
        var replaced = given.Select( file => file.Path ).ToHashSet( StringComparer.Ordinal );
        return await Book.LoadBytesAsync( "book.epub", await ArchiveAsync( [ .. entries.Where( entry => !replaced.Contains( entry.Item1 ) ), .. given ] ), ct: TestContext.Current.CancellationToken );
    }

    // XHTML closes an empty element in its own tag. DocBook writes every anchor so, and the views and the validation showed the text that followed
    // inside it, hundreds of identifiers as repeated, and nothing at all of a chapter after an empty title or script.
    [ Fact( DisplayName = "XHTML reads with the elements and the text that XML gives it" ) ]
    public async Task EmptyElementsStayEmpty()
    {
        var book = await ProducedAsync( Xhtml( "<h1><a id='t'/>Title</h1><p id='p'><a id=\"a>b\"/>One<br></br>two<span/> <!-- <i/> --></p><pre><![CDATA[a < b]]></pre>",
            "<script src='s.js'/><style><![CDATA[p > b { color: red }]]></style><style>p &gt; i {}</style>" ).Replace( "<title>T</title>", "<title/>", StringComparison.Ordinal ) );
        var dom = Assert.Single( book.Documents ).Dom;
        Assert.Equal( "TitleOnetwo a < b", dom.Body!.TextContent );
        Assert.Equal( [ "t", "p", "a>b" ], dom.QuerySelectorAll( HtmlGrammar.IdentifiedElements ).Select( element => element.Id ) );
        Assert.All( dom.QuerySelectorAll( "a, span" ), element => Assert.Equal( "", element.TextContent ) );
        Assert.Single( dom.QuerySelectorAll( "br" ) );
        Assert.Equal( [ "p > b { color: red }", "p > i {}" ], dom.QuerySelectorAll( "style" ).Select( element => element.TextContent ) );
    }

    // The views find an element of the source by its reference (#453, source anchors), so it leads to the text as it was written.
    [ Fact( DisplayName = "Source references lead to the text as it was written" ) ]
    public void ReferencesLeadToTheSource()
    {
        var source = Xhtml( "\r\n<p><a id='a'/>x<![CDATA[<&]]></p>\n<p id='b'>y<br/></p><p id='c'/><div id='d'><i/></div>", "<script/><style>a &gt; b {}</style>" );
        using var document = SourceDom.Parse( source );
        foreach ( var element in document.All )
        {
            var position = element.SourceReference!.Position;
            Assert.StartsWith( "<" + element.LocalName, source[ position.Index .. ], StringComparison.Ordinal );
            Assert.Equal( source.AsSpan( 0, position.Index ).Count( '\n' ) + 1, position.Line );
        }
        Assert.Equal( source.IndexOf( "<i/>", StringComparison.Ordinal ), document.QuerySelector( "i" )!.SourceReference!.Position.Index );
    }

    // HTML gives <a/> another meaning than XML, and a page without a declaration of XHTML is HTML.
    [ Fact( DisplayName = "HTML keeps the reading of HTML" ) ]
    public void HtmlStaysHtml()
    {
        using var document = SourceDom.Parse( "<html><body><p><a id='a'/>text</p></body></html>" );
        Assert.Equal( "text", document.GetElementById( "a" )!.TextContent );
    }

    // An edited document is written as XML (#643): a script is escaped, and the declaration has the one value that EPUBCheck accepts.
    [ Fact( DisplayName = "An edited document with a script stays well-formed" ) ]
    public async Task EditedScriptStaysWellFormed()
    {
        var book = await ProducedAsync( Xhtml( "<p>Text</p>", "<meta http-equiv='Content-Type' content='text/html; charset=iso-8859-1'/><script><![CDATA[if (a < b && c) d();]]></script>" ) );
        var document = Assert.Single( book.Documents );
        document.Edit( dom => dom.QuerySelector( "p" )!.TextContent = "Other" );
        var written = document.Serialize();
        SourceText.ValidateXhtml( written );
        Assert.Contains( "content=\"text/html; charset=utf-8\"", written, StringComparison.Ordinal );
        using var reopened = SourceDom.Parse( written );
        Assert.Equal( "if (a < b && c) d();", reopened.QuerySelector( "script" )!.TextContent );
    }

    // EPUB 2 packages state a document type (#453: it is passed over, nothing external is read), and tools repeat identifiers.
    [ Theory( DisplayName = "A package as older and careless tools write it opens" ) ]
    [ InlineData( "<!DOCTYPE package PUBLIC '+//ISBN 0-9673008-1-9//DTD OEB 1.2 Package//EN' 'http://127.0.0.1:1/oebpkg12.dtd'>", "" ) ]
    [ InlineData( "", "<item id='c' href='other.css' media-type='text/css'/>" ) ]
    [ InlineData( "", "<item href='../../../away.xhtml' media-type='application/xhtml+xml'/><item id='r' href='/root.xhtml' media-type='application/xhtml+xml'/>" ) ]
    public async Task PackageHabits( string prolog, string items )
    {
        var book = await ProducedAsync( Xhtml( "<p>Text</p>" ), prolog + Package( items ) );
        Assert.Equal( ChapterPath, Assert.Single( book.Documents ).Path );
        Assert.Empty( book.ImportWarnings );
    }

    // The reading order is the same as in the package, whatever case, parameter or old name the media type has.
    [ Fact( DisplayName = "A chapter with an old or wrong media type stays in the reading order" ) ]
    public async Task WrongMediaTypes()
    {
        string[] types = [ "Application/XHTML+XML", "application/xhtml+xml; charset=utf-8", "text/x-oeb1-document", "application/octet-stream" ];
        var items = string.Concat( types.Select( ( type, index ) => $"<item id='c{index}' href='{index}.html' media-type='{type}'/>" ) );
        var spine = string.Concat( types.Select( ( _, index ) => $"<itemref idref='c{index}'/>" ) );
        var book = await ProducedAsync( Xhtml( "" ),
            Package( items, spine ),
            [ .. types.Select( ( type, index ) => ( $"EPUB/{index}.html", Encoding.UTF8.GetBytes( Xhtml( $"<p>{type}</p>" ) ) ) ) ] );
        Assert.Equal( types, book.Documents.Select( document => document.Dom.Body!.TextContent ) );
    }

    [ Fact( DisplayName = "A place in the reading order that names no file is reported" ) ]
    public async Task MissingSpineItems()
    {
        var book = await ProducedAsync( Xhtml( "" ), Package( "<item id='gone' href='gone.xhtml' media-type='application/xhtml+xml'/>", "<itemref idref='c'/><itemref idref='gone'/><itemref idref='unknown'/>" ) );
        Assert.Equal( new[] { "EPUB/gone.xhtml", "unknown" }.Select( name => ErrorText.Format( BookModelErrors.MissingSpineDocument, name ) ), book.ImportWarnings );
    }

    // A reference that leads out of the book costs its picture or its stylesheet, never the book. Windows and Unix read a path from the root alike.
    [ Theory( DisplayName = "A stylesheet link that leads nowhere does not keep a book from opening" ) ]
    [ InlineData( "../../../s.css" ) ]
    [ InlineData( "/s.css" ) ]
    [ InlineData( "css\\s.css" ) ]
    [ InlineData( "mailto:a%40b@c" ) ]
    public async Task LinksOutOfTheBook( string href )
    {
        var book = await ProducedAsync( Xhtml( "<p>Text</p>", $"<link rel='stylesheet' href='{href}'/>" ) );
        Assert.Equal( "Text", Assert.Single( book.Documents ).Dom.Body!.TextContent );
        Assert.Null( Book.FindPath( ChapterPath, href ) );
        Assert.Equal( href.StartsWith( "mailto", StringComparison.Ordinal ), Book.IsRemote( href ) );
    }

    // #451: the source keeps the encoding it declares. A stylesheet is only shown, so one sign that does not decode costs nothing else.
    [ Fact( DisplayName = "A stylesheet in a legacy encoding opens with the book" ) ]
    public async Task LegacyStylesheets()
    {
        byte[] undeclared = [ .. "/* "u8, 0xA9, .. " */ p { color: red }"u8 ], declared = [ .. "@charset \"iso-8859-2\"; p::before { content: '"u8, 0xB9, .. "' }"u8 ];
        var book = await ProducedAsync( Xhtml( "<p>Text</p>", "<link rel='stylesheet' href='a.css'/><link rel='stylesheet' href='b.css'/>" ), null, ( "EPUB/a.css", undeclared ), ( "EPUB/b.css", declared ) );
        var styles = Assert.Single( book.Documents ).Dom.QuerySelectorAll( "style" ).Select( style => style.TextContent ).ToArray();
        Assert.Contains( "p { color: red }", styles[ 0 ], StringComparison.Ordinal );
        Assert.Contains( "content: '\u0161'", styles[ 1 ], StringComparison.Ordinal );
        Assert.Equal( undeclared, ( await Book.LoadBytesAsync( "book.epub", await book.ExportBytesAsync( TestContext.Current.CancellationToken ), ct: TestContext.Current.CancellationToken ) ).Resources[ "EPUB/a.css" ] );
    }

    // #451: XML without a declaration is UTF-8. The name in the metadata, which converters leave from the page they started with, is for HTML.
    [ Fact( DisplayName = "The encoding named in the metadata does not garble text that is UTF-8" ) ]
    public void MetadataDoesNotGarbleUtf8()
    {
        const string head = "<meta http-equiv='Content-Type' content='text/html; charset=iso-8859-2'/>";
        Assert.Contains( "\u0161\u045B", Book.Decode( Encoding.UTF8.GetBytes( Xhtml( "<p>\u0161\u045B</p>", head ) ) ), StringComparison.Ordinal );
        Assert.Contains( "\u0161", Book.Decode( Encoding.GetEncoding( "iso-8859-2" ).GetBytes( Xhtml( "<p>\u0161</p>", head ) ) ), StringComparison.Ordinal );
    }

    [ Fact( DisplayName = "A refusal names the file that cannot be read" ) ]
    public async Task RefusalsNameTheFile()
    {
        byte[] undecodable = [ .. "<html xmlns='http://www.w3.org/1999/xhtml'><body>"u8, 0xE9, .. "</body></html>"u8 ];
        Assert.StartsWith( ChapterPath + ": ", ( await Assert.ThrowsAsync<InvalidDataException>( () => ProducedAsync( undecodable ) ) ).Message, StringComparison.Ordinal );
        Assert.StartsWith( PackagePath + ": ", ( await Assert.ThrowsAsync<InvalidDataException>( () => ProducedAsync( Xhtml( "" ), "<package>&" ) ) ).Message, StringComparison.Ordinal );
    }

    // A protected book named bytes that no encoding holds; the obfuscation of fonts protects no text (EPUB 3.3, section 4.4).
    [ Fact( DisplayName = "A book with copy protection is refused as one" ) ]
    public async Task ProtectedBook()
    {
        var encryption = Encoding.UTF8.GetBytes( "<encryption><EncryptedData><EncryptionMethod Algorithm='http://www.w3.org/2001/04/xmlenc#aes128-cbc'/>"
            + $"<CipherData><CipherReference URI='{ChapterPath}'/></CipherData></EncryptedData></encryption>" );
        var refusal = await Assert.ThrowsAsync<InvalidDataException>( () => ProducedAsync( [ 0x93, 0x00, 0xFF ], null, ( EpubFormat.EncryptionPath, encryption ) ) );
        Assert.Equal( ErrorText.Format( BookModelErrors.EPUBIsProtected, ChapterPath ), refusal.Message );
    }

    // A PDF may stand beside the book in the container, and some tools write the path from the root.
    [ Fact( DisplayName = "The container leads to the package among other formats of the book" ) ]
    public async Task ContainerWithOtherFormats()
    {
        var container = Encoding.UTF8.GetBytes( $"<container><rootfiles><rootfile full-path='b.pdf' media-type='application/pdf'/><rootfile full-path='/{PackagePath}' media-type='application/oebps-package+xml'/></rootfiles></container>" );
        Assert.Equal( PackagePath, ( await ProducedAsync( Xhtml( "" ), null, ( EpubFormat.ContainerPath, container ) ) ).PackagePath );
    }

    // Archives of macOS write an accent as a sign of its own, and archives of Windows separate folders with a backslash.
    [ Theory( DisplayName = "File names of other systems lead to their files" ) ]
    [ InlineData( "EPUB/c\u0301.xhtml", "\u0107.xhtml" ) ]
    [ InlineData( "EPUB\\two.xhtml", "two.xhtml" ) ]
    public async Task ArchiveNames( string stored, string listed )
    {
        var book = await ProducedAsync( Xhtml( "" ), Package( $"<item id='two' href='{listed}' media-type='application/xhtml+xml'/>", "<itemref idref='two'/>" ), ( stored, Encoding.UTF8.GetBytes( Xhtml( "Two" ) ) ) );
        Assert.Equal( ( "EPUB/" + listed, "Two" ), ( Assert.Single( book.Documents ).Path, book.Documents[ 0 ].Dom.Body!.TextContent ) );
    }
}
