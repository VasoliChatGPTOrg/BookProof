using Vipl.BookProof.EpubNavigation;
using Xunit;
using NavigationRules = Vipl.BookProof.Navigation.ContentsNavigation;

namespace Vipl.BookProof.Navigation.Tests;

// #650 and #667. Preserve the original CoreSuite.ReadingContents cases and assertions with their owner.
public sealed partial class NavigationSuite
{
    // Issue #365: Contents navigation is distinct from Resources; this protects following the table of contents
    // into the book and the fallback to spine headings with stable anchors.
    [ Fact( DisplayName = "Reading contents follow the table of contents into the book and fall back to spine headings with stable anchors" ) ]
    public async Task FollowsContents()
    {
        var listed = BookContents.Read( await ContentsBook( ContentsNavigation ) );
        Assert.True( Lists( listed, ( "First chapter", "a.xhtml", null, 0 ), ( "Detail", "a.xhtml", "detail", 1 ), ( "Second chapter", "b.xhtml", null, 0 ) ),
            "The table of contents was not read as reading contents: " + string.Join( "; ", listed ) );
        // Without a table of contents the spine documents speak through their headings; other resources are not contents.
        const string landmarksOnly = "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>N</title></head><body><nav epub:type='landmarks'><ol><li><a href='a.xhtml'>Start</a></li></ol></nav></body></html>";
        var book = await ContentsBook( landmarksOnly );
        var headings = BookContents.Read( book );
        Assert.True( Lists( headings, ( "A", "a.xhtml", null, 0 ), ( "B", "b.xhtml", null, 0 ), ( "Section", "b.xhtml", "section", 1 ) ) && headings.All( entry => entry.SourceOffset is not null ) && headings.All( entry => entry.Path != "extra.xhtml" ),
            "Spine headings were not read as reading contents: " + string.Join( "; ", headings ) );
        // Equal heading names stay apart by their position, and a draft preview replaces the committed document.
        const string draft = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>A</title></head><body><h1>Same</h1><p>One</p><h1>Same</h1><p>no heading text follows</p><h2> </h2></body></html>";
        var drafted = BookContents.Read( book, path => path == "a.xhtml" ? draft : book.GetDocumentSource( path ) );
        var same = drafted.Where( entry => entry.Path == "a.xhtml" ).ToArray();
        Assert.True( same.Length == 2 && same.All( entry => entry.Label == "Same" ) && same[ 0 ].SourceOffset < same[ 1 ].SourceOffset, "Equal headings of a draft were merged or an empty heading was listed" );
        const string plain = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>A</title></head><body><p>Text only</p></body></html>";
        var unnamed = BookContents.Read( book, path => path == "a.xhtml" ? plain : book.GetDocumentSource( path ) );
        Assert.True( unnamed[ 0 ] is { Label: "a.xhtml", Path: "a.xhtml", ElementId: null, Depth: 0, SourceOffset: null }, "A document without headings is not listed by its file name" );
        return;
        static bool Lists( IEnumerable<ContentsEntry> entries, params ( string Label, string Path, string? ElementId, int Depth )[] expected ) => entries.Select( entry => ( entry.Label, entry.Path, entry.ElementId, entry.Depth ) ).SequenceEqual( expected );
    }

    // Issue #365 (follow the table of contents into the book): EPUB 2 has it in the NCX, whose labels the headings do not replace. #589 read it for
    // the print only, so the reader saw file names and the publication dashboard (#465) called the contents missing.
    [ Fact( DisplayName = "Reading contents of an EPUB 2 book follow its NCX" ) ]
    public async Task FollowsNcx()
    {
        const string ncx = "<!DOCTYPE ncx PUBLIC '-//NISO//DTD ncx 2005-1//EN' 'http://127.0.0.1:1/ncx.dtd'><ncx xmlns='http://www.daisy.org/z3986/2005/ncx/' version='2005-1'><navMap>"
            + "<navPoint id='n1'><navLabel><text>First\n part</text></navLabel><content src='a.html'/>"
            + "<navPoint id='n2'><navLabel><text>Detail</text></navLabel><content src='a.html#d%20e'/></navPoint></navPoint>"
            + "<navPoint id='n3'><navLabel><text>Away</text></navLabel><content src='../../gone.html'/></navPoint></navMap></ncx>";
        const string chapter = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>A</title></head><body><p id='d e'>No heading</p></body></html>";
        var book = await EpubBook( "two.epub", "book.opf", new Dictionary<string, string>
        {
            [ "book.opf" ] = "<package xmlns='http://www.idpf.org/2007/opf' version='2.0'><metadata/><manifest><item id='ncx' href='toc.ncx' media-type='application/x-dtbncx+xml'/>"
                + "<item id='a' href='a.html' media-type='application/xhtml+xml'/></manifest><spine toc='ncx'><itemref idref='a'/></spine></package>",
            [ "toc.ncx" ] = ncx,
            [ "a.html" ] = chapter
        } );
        Assert.True( BookContents.Listed( book ) );
        Assert.Equal( [ new( "First part", "a.html", null, 0 ), new ContentsEntry( "Detail", "a.html", "d e", 1 ) ], BookContents.Read( book ) );
    }

    // Issue #365: a navigation document that is not well-formed ended the reading contents; the headings speak instead.
    [ Fact( DisplayName = "Reading contents survive a navigation document that is not well-formed" ) ]
    public async Task SurvivesMalformedNavigation()
    {
        var book = await ContentsBook( ContentsNavigation.Replace( "</nav>", "&</nav>", StringComparison.Ordinal ) );
        Assert.False( BookContents.Listed( book ) );
        Assert.NotEmpty( BookContents.Read( book ) );
        Assert.Equal( 0, SourcePages.Read( book ).Unresolved );
    }

    // Issue #436: the reading contents filter with ancestors, show the path to an entry, mark missing targets and
    // keep a back and forward history; this protects those behaviours and the bound on the history.
    [ Fact( DisplayName = "Contents navigation filters with ancestors, names the path to an entry, finds the entry being read, marks missing targets and keeps a bounded back and forward history" ) ]
    public async Task FiltersWithAncestors()
    {
        var book = await ContentsBook( ContentsNavigation );
        var entries = BookContents.Read( book );
        Assert.True( BookContents.Listed( book ), "A book with a table of contents is not reported as listed" );
        Assert.True( NavigationRules.Filter( entries, " " ).SequenceEqual( [ 0, 1, 2 ] ), "An empty filter hides entries" );
        Assert.True( NavigationRules.Filter( entries, " DETAIL " ).SequenceEqual( [ 0, 1 ] ), "A match is shown without the entry it stands under" );
        Assert.True( NavigationRules.Filter( entries, "second" ).SequenceEqual( [ 2 ] ) && NavigationRules.Filter( entries, "absent" ).IsEmpty, "The filter does not keep exactly the matching entries" );
        Assert.True( NavigationRules.Breadcrumb( entries, 1 ).SequenceEqual( [ 0, 1 ] ) && NavigationRules.Breadcrumb( entries, 2 ).SequenceEqual( [ 2 ] ) && NavigationRules.Breadcrumb( entries, - 1 ).IsEmpty && NavigationRules.Breadcrumb( entries, 3 ).IsEmpty,
            "The path to an entry is wrong" );
        Assert.True( NavigationRules.Find( entries, "a.xhtml", "detail", null ) == 1 && NavigationRules.Find( entries, "a.xhtml", "other", null ) == - 1, "An entry is not found by its exact place" );
        Assert.True( NavigationRules.MissingAnchors( entries, book.GetDocumentSource ).IsEmpty, "An existing target is reported missing" );
        var broken = await ContentsBook( ContentsNavigation.Replace( "a.xhtml#detail", "a.xhtml#gone", StringComparison.Ordinal ) );
        Assert.True( NavigationRules.MissingAnchors( BookContents.Read( broken ), broken.GetDocumentSource ).SequenceEqual( [ 1 ] ), "A missing target element is not reported" );
        // Without a table of contents the place inside a document selects the heading it stands under.
        const string landmarksOnly = "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>N</title></head><body><nav epub:type='landmarks'><ol><li><a href='a.xhtml'>Start</a></li></ol></nav></body></html>";
        var unlisted = await ContentsBook( landmarksOnly );
        var headings = BookContents.Read( unlisted );
        Assert.False( BookContents.Listed( unlisted ), "Headings are reported as a table of contents" );
        Assert.True( Current( "b.xhtml", null ) == 1 && Current( "b.xhtml", headings[ 2 ].SourceOffset ) == 2 && Current( "b.xhtml", headings[ 2 ].SourceOffset - 1 ) == 1 && Current( "extra.xhtml", 0 ) == - 1,
            "The entry being read is not the last heading at or before the place" );
        var history = new NavigationHistory<string>();
        Assert.True( history is { CanGoBack: false, CanGoForward: false } && history.Back() is null && history.Forward() is null, "An empty history moves" );
        history.Visit( "a" );
        history.Visit( "b" );
        history.Visit( "b" );
        history.Visit( "c" );
        Assert.True( history.Count == 3 && history.Back() == "b" && history.Back() == "a" && !history.CanGoBack && history.Forward() == "b", "Back and Forward do not walk the visited places" );
        history.Visit( "d" );
        Assert.True( history is { Count: 3, CanGoForward: false, Current: "d" } && history.Back() == "b", "A new place did not drop the places ahead of it" );
        for ( var place = 0; place < NavigationHistory<string>.Capacity + 5; place ++ )
        {
            history.Visit( "p" + place );
        }

        Assert.True( history.Count == NavigationHistory<string>.Capacity && history.Current == "p" + ( NavigationHistory<string>.Capacity + 4 ), "The history is not bounded" );
        history.Clear();
        Assert.True( history is { Count: 0, Current: null, CanGoBack: false }, "Clear left places" );
        return;

        int Current( string path, int? place ) => NavigationRules.Current( headings, path, place, index => headings[ index ].SourceOffset );
    }
}
