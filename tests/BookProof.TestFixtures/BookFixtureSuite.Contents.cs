using Vipl.BookProof.Core;

namespace Vipl.BookProof.TestFixtures;

public abstract partial class BookFixtureSuite
{
    protected const string ContentsNavigation = """
        <html xmlns="http://www.w3.org/1999/xhtml" xmlns:epub="http://www.idpf.org/2007/ops"><head><title>Contents</title></head><body>
        <nav epub:type="toc" id="toc"><h1>Contents</h1>
          <ol class="toc-list">
            <li class="part"><a href="a.xhtml" class="chapter-link">First <em>chapter</em></a>
              <ol>
                <li><a href="a.xhtml#detail">Detail</a></li>
              </ol>
            </li>
            <li><a href="b.xhtml">Second chapter</a></li>
          </ol>
        </nav>
        <nav epub:type="landmarks"><ol><li><a epub:type="bodymatter" href="a.xhtml">Start</a></li></ol></nav>
        </body></html>
        """;

    /// <summary>A two-chapter EPUB with a document outside the spine and the given navigation document.</summary>
    protected static Task<Book> ContentsBook( string navigation ) => EpubBook( "contents.epub",
        "package.opf",
        new Dictionary<string, string>
        {
            [ "package.opf" ] = "<package xmlns='http://www.idpf.org/2007/opf' version='3.0'><metadata/><manifest><item id='a' href='a.xhtml' media-type='application/xhtml+xml'/><item id='b' href='b.xhtml' media-type='application/xhtml+xml'/><item id='extra' href='extra.xhtml' media-type='application/xhtml+xml'/><item id='nav' href='nav.xhtml' media-type='application/xhtml+xml' properties='nav'/></manifest><spine><itemref idref='a'/><itemref idref='b'/></spine></package>",
            [ "a.xhtml" ] = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>A</title></head><body><h1>A</h1><p id='detail'>Detail</p></body></html>",
            [ "b.xhtml" ] = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>B</title></head><body><h1>B</h1><h2 id='section'>Section</h2></body></html>",
            [ "extra.xhtml" ] = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Extra</title></head><body><p>Extra</p></body></html>",
            [ "nav.xhtml" ] = navigation
        } );

    /// <summary>The contents fixture book, open as the revision of a new session.</summary>
    protected static async Task<( Book Book, EditingSession Session )> ContentsSession()
    {
        var book = await ContentsBook( ContentsNavigation );
        return ( book, new EditingSession( new ReviewProject
        {
            After = book
        } ) );
    }
}
