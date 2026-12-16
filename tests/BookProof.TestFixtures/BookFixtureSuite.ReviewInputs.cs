using System.Text;
using System.Xml.Linq;
using Vipl.BookProof.Core;

namespace Vipl.BookProof.TestFixtures;

/// <summary>Shared document inputs for transactional editing and independent comparison analysis (#650, #656).</summary>
public abstract partial class BookFixtureSuite
{
    protected const string FootnoteMarkup = "<aside id='n1' epub:type='footnote'><a href='#r1'>1</a><p>Tekst fusnote.</p></aside>";
    protected const string NoteReferenceMarkup = "<a id='r1' href='#n1' epub:type='noteref'>[1]</a>";

    protected static async Task<Book> ResourceBook()
    {
        var book = await LoadSourceSample( "revision.epub" );
        var package = Book.ReadXml( book.Resources[ "book.opf" ] );
        var ns = package.Root!.Name.Namespace;
        package.Descendants( ns + "manifest" ).Single().Add( new XElement( ns + "item",
            new XAttribute( "id", "theme" ), new XAttribute( "href", "theme.css" ), new XAttribute( "media-type", "text/css" ) ) );
        book.Resources[ "book.opf" ] = [ .. Encoding.UTF8.GetBytes( package.ToString() ) ];
        book.Resources[ "theme.css" ] = [ .. "p { font-size: 18px; }\n"u8 ];
        book.Resources[ "asset.bin" ] = [ 0, 127, 255 ];
        await book.ReplaceDocumentSourceAsync( "book.xhtml", book.GetDocumentSource( "book.xhtml" )
            .Replace( "</head>", "<link rel='stylesheet' href='theme.css'/></head>", StringComparison.Ordinal ) );
        return await Book.LoadBytesAsync( "resources.epub", await book.ExportBytesAsync() );
    }

    // The package draft with its title set to title, serialized without reformatting the rest of the package.
    protected static string RetitledPackage( SourceBuffer package, string title )
    {
        var xml = XDocument.Parse( package.Draft );
        xml.Descendants().Single( element => element.Name.LocalName == "title" ).Value = title;
        return xml.ToString( SaveOptions.DisableFormatting );
    }

    protected static async Task<( EditingSession Session, Comparison Comparison )> BatchFixture( long historyBytes = EditingSession.DefaultHistoryByteLimit )
    {
        var before = await ChapterBook( ( "a.xhtml", "<p>First old ending. Another old ending.</p>" ), ( "b.xhtml", "<p>Third old ending. Fourth old ending.</p>" ) );
        var after = await ChapterBook( ( "a.xhtml", "<p>First new ending. Another new ending.</p>" ), ( "b.xhtml", "<p>Third new ending. Fourth new ending.</p>" ) );
        var session = new EditingSession( new ReviewProject
        {
            Before = before,
            After = after
        }, historyByteLimit: historyBytes );
        var comparison = ComparisonEngine.Compare( before, after, session.Project.Options );
        return ( session, comparison );
    }
}
