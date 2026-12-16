using System.Xml.Linq;
using Vipl.BookProof.Core;
using Vipl.BookProof.Core.Markup;

namespace Vipl.BookProof.TestFixtures;

public abstract partial class BookFixtureSuite
{
    // #650 and #667. Core and Review compare the same in-memory chapter fixtures.
    /// <summary>Original and revision one-chapter books with the given bodies.</summary>
    protected static async Task<( Book Before, Book After )> ChapterPair( string before, string after )
        => ( await ChapterBook( ( "chapter.xhtml", before ) ), await ChapterBook( ( "chapter.xhtml", after ) ) );

    /// <summary>The chapter pair and its comparison with default options.</summary>
    protected static async Task<( Book Before, Book After, Comparison Comparison )> ComparedChapters( string before, string after )
    {
        var ( original, revision ) = await ChapterPair( before, after );
        return ( original, revision, ComparisonEngine.Compare( original, revision, new() ) );
    }

    /// <summary>
    /// Parses the source, so markup that is not well-formed XML fails the test, and checks that its root is the html element.
    /// Issue #500 (TD-53): it replaces the parse calls whose result the tests dropped.
    /// </summary>
    protected static void CheckXhtmlDocument( string source ) => Check( XDocument.Parse( source ).Root?.Name.LocalName == HtmlTags.Html, "The source is not an XHTML document" );

    // Shared by the font class and structural source command tests: one owner for the ordinal offset of a text in a
    // source, required by the duplicate-code gate (scripts/check_clones.py);
    // owner request 2026-12-06 to refactor instead of extending the test clone list.
    protected static int OffsetOf( string source, string text ) => source.IndexOf( text, StringComparison.Ordinal );

    protected const string CitationChapter = "chapter.xhtml";
    protected const string CitationLead = "Увод 📖 ";
    protected const string CitationParagraph = "<p id='ref'>" + CitationLead + "(<em>Жић</em>, 2024)</p>";

    protected static Task<Book> CitationBook() => ChapterBook( ( CitationChapter, "<h1>Title</h1>\n" + CitationParagraph ),
        ( "appendix.xhtml", "<p>Appendix</p>" ) );

    protected static Task<Book> ChapterBook( params ( string Path, string Body )[] chapters ) => SpineBook( "chapters.epub",
        [ .. chapters.Select( chapter => ( chapter.Path, $"<html xmlns='http://www.w3.org/1999/xhtml'><head><title>{chapter.Path}</title></head><body>\n{chapter.Body}\n</body></html>" ) ) ] );

    /// <summary>The book <paramref name="name"/> loaded from an EPUB whose <paramref name="files"/> hold UTF-8 text.</summary>
    protected static async Task<Book> EpubBook( string name, string package, IEnumerable<KeyValuePair<string, string>> files ) =>
        await Book.LoadBytesAsync( name, await EpubBytes( package, files ) );

    /// <summary>
    /// The book <paramref name="name"/> whose spine lists the <paramref name="spine"/> content documents in their order. Its
    /// manifest also lists the <paramref name="outside"/> documents, which the spine leaves out, each with its manifest
    /// properties, such as <c>nav</c> for the navigation document.
    /// </summary>
    protected static Task<Book> SpineBook( string name, IReadOnlyList<( string Path, string Source )> spine,
        params ( string Path, string Source, string? Properties )[] outside )
    {
        var items = spine.Select( ( document, index ) => $"<item id='c{index}' href='{document.Path}' media-type='application/xhtml+xml'/>" )
            .Concat( outside.Select( ( document, index ) => $"<item id='o{index}' href='{document.Path}' media-type='application/xhtml+xml'{Properties( document.Properties )}/>" ) );
        var order = spine.Select( ( _, index ) => $"<itemref idref='c{index}'/>" );
        var files = new Dictionary<string, string>
        {
            [ "package.opf" ] = $"<package xmlns='http://www.idpf.org/2007/opf' version='3.0'><metadata/><manifest>{string.Concat( items )}</manifest><spine>{string.Concat( order )}</spine></package>"
        };
        foreach ( var ( path, source ) in spine.Concat( outside.Select( document => ( document.Path, document.Source ) ) ) )
        {
            files[ path ] = source;
        }

        return EpubBook( name, "package.opf", files );

        static string Properties( string? properties ) => properties is null ? "" : $" properties='{properties}'";
    }
}
