using System.Xml.Linq;
using Vipl.BookProof.Core;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.EpubNavigation.Localization;
using Xunit;

namespace Vipl.BookProof.EpubNavigation.Tests;

// #463: "Reorder/split/merge/rename/reparent through existing or individually tracked atomic operations; update nav and links safely …
// Test move across chapters, … Undo, invalid refs and draft preservation."
public sealed partial class EpubNavigationSuite
{
    private const string First = "text/one.xhtml";
    private const string Second = "text/two.xhtml";
    private const string Third = "three.xhtml";
    private const string EpubPrefix = " xmlns:epub='http://www.idpf.org/2007/ops'";
    private const string FormulaMarkup = "<p id='formula'><math xmlns='http://www.w3.org/1998/Math/MathML'><mi>x</mi></math></p>";
    private const string DrawingMarkup = "<p id='drawing'><svg xmlns='http://www.w3.org/2000/svg' width='1' height='1'/></p>";

    [ Fact( DisplayName = "Merging adds the next document to the end of a chapter, removes its file and leads every link, ID list, contents entry and guide reference to where its content is now, as one Undo step" ) ]
    public async Task MergesWithNext()
    {
        var session = await NovelSession(
            Chapter( "<section id='ch1'>\n<h1 id='title'>One</h1>\n<p id='p1'><a href='two.xhtml'>all</a> <a href='two.xhtml#note'>note</a> <a href='two.xhtml#gone'>gone</a></p>\n</section>" ),
            Chapter( "<h1 id='title'>Two</h1>\n<p id='note' aria-labelledby='title note'><a href='#title'>own</a> <a href='one.xhtml#p1'>back</a> <a href='one.xhtml'>first</a> <a epub:type='noteref' href='../three.xhtml#n1'>1</a></p>",
                " class='intro'",
                EpubPrefix + " xml:lang='sr'" ),
            "<p id='n1'><a href='text/two.xhtml#note'>back</a> <a href='text/two.xhtml'>all</a></p>" );
        var original = Files( session );

        var move = await session.MergeWithNextAsync( First, ct: TestContext.Current.CancellationToken );

        var merged = Source( session, First );
        const string Expected = """
            <html xmlns:epub="http://www.idpf.org/2007/ops" xmlns='http://www.w3.org/1999/xhtml'><head><title>Chapter</title><link rel='stylesheet' href='../style.css'/></head><body>
            <section id='ch1'>
            <h1 id='title'>One</h1>
            <p id='p1'><a href='#chapter-1'>all</a> <a href='#note'>note</a> <a href='#gone'>gone</a></p>
            </section>
            <section xml:lang="sr" lang="sr" id="chapter-1" class='intro'>
            <h1 id='title-1'>Two</h1>
            <p id='note' aria-labelledby='title-1 note'><a href='#title-1'>own</a> <a href='one.xhtml#p1'>back</a> <a href='one.xhtml'>first</a> <a epub:type='noteref' href='../three.xhtml#n1'>1</a></p>
            </section>
            </body></html>
            """;
        Assert.Equal( Expected.ReplaceLineEndings( "\n" ), merged );
        Assert.Equal( [ First, Third ], session.Project.After!.Documents.Select( document => document.Path ) );
        Assert.Equal( [ "text/one.xhtml", "text/one.xhtml#chapter-1", "text/one.xhtml#note", "three.xhtml" ], Links( session, "nav.xhtml" ) );
        Assert.Equal( [ "text/one.xhtml#note", "text/one.xhtml#chapter-1" ], Links( session, Third ).Where( link => link.EndsWith( "xhtml", StringComparison.Ordinal ) || link.Contains( '#' ) ) );
        var package = XDocument.Parse( Source( session, "package.opf" ) );
        Assert.Equal( "text/one.xhtml#chapter-1", ( string? ) package.Descendants().Single( element => element.Name.LocalName == "reference" ).Attribute( "href" ) );
        Assert.DoesNotContain( package.Descendants().Attributes(), attribute => attribute.Value is "two" or Second );
        Assert.Equal( ( Second, First ), ( move.From.Path, move.To.Path ) );
        Assert.Equal( " xml:lang=\"sr\" lang=\"sr\" id=\"chapter-1\" class='intro'>", merged.Substring( move.To.Start, merged.IndexOf( '>', move.To.Start ) - move.To.Start + 1 ) );
        Assert.Equal( [ KeyValuePair.Create( "title", "title-1" ) ], move.ChangedIds );
        await CheckUndo( session, original );
    }

    // "atomic operations; update nav and links safely". Nothing leads to the second half of a document that was just split, so it needs no ID to be
    // found by, and the halves become the same document again.
    [ Fact( DisplayName = "A document that was split is the same again when its halves are merged" ) ]
    public async Task MergesWhatWasSplit()
    {
        var session = await NovelSession( Chapter( "<h1>One</h1>\n<p>Before <a href='two.xhtml'>two</a></p>\n\n<p>After</p>" ), Chapter( "<p>Two</p>" ) );
        var original = Files( session );
        await session.SplitDocumentAsync( First, original[ First ], original[ First ].IndexOf( "<p>After", StringComparison.Ordinal ), "half.xhtml", ct: TestContext.Current.CancellationToken );
        Assert.Equal( [ First, "text/half.xhtml", Second, Third ], session.Project.After!.Documents.Select( document => document.Path ) );
        await session.MergeWithNextAsync( First, ct: TestContext.Current.CancellationToken );
        var merged = Files( session );
        Assert.True( original.Remove( "package.opf", out var package ) & merged.Remove( "package.opf", out var written ) );
        Assert.Equal( original[ First ], merged[ First ] );
        Assert.Equal( original, merged );
        Assert.True( XNode.DeepEquals( XDocument.Parse( package! ), XDocument.Parse( written! ) ), written );
    }

    [ Theory( DisplayName = "Joined content gets its own section only when its body states something else than the body it comes to" ) ]
    [ InlineData( "3.0", " class='chapter'", " class='chapter'", "<p id='a'>A</p>\n<p id='b'>B</p>" ) ]
    [ InlineData( "3.0", " class='chapter'", "", "<p id='a'>A</p>\n<p id='b'>B</p>" ) ]
    [ InlineData( "3.0", "", " epub:type='bodymatter'" + EpubPrefix, "<p id='a'>A</p>\n<section id=\"chapter-1\" epub:type='bodymatter'" + EpubPrefix + ">\n<p id='b'>B</p>\n</section>" ) ]
    [ InlineData( "2.0", "", " class='chapter'", "<p id='a'>A</p>\n<div id=\"chapter-1\" class='chapter'>\n<p id='b'>B</p>\n</div>" ) ]
    public async Task KeepsWhatTheBodyStates( string version, string first, string second, string expected )
    {
        var session = await NovelSession( Chapter( "<p id='a'>A</p>", first ), Chapter( "<p id='b'>B</p>", second ), version: version );
        await session.MergeWithNextAsync( First, ct: TestContext.Current.CancellationToken );
        Assert.Equal( $"<body{first}>\n{expected}\n</body></html>", Source( session, First )[ Source( session, First ).IndexOf( "<body", StringComparison.Ordinal ).. ] );
    }

    [ Fact( DisplayName = "Moving blocks to the next document puts them first in its section, gives a taken ID a new one and keeps links and ID lists on both sides leading to the same elements" ) ]
    public async Task MovesBlocksForward()
    {
        var session = await NovelSession(
            Chapter( "<p id='p1' aria-describedby='p3'>One <a href='#p3'>three</a></p>\n<p id='p2'>Two <a href='#p1'>one</a> <a href='#p3'>three</a></p>\n<p id='p3' aria-describedby='p1 p2'>Three</p>\n<p id='p4' aria-labelledby='p3 p1'>Four</p>" ),
            Chapter( "<section id='ch2'>\n<p id='p3'>Own <a href='#p3'>self</a> <a href='one.xhtml#p3'>other</a> <a href='one.xhtml'>first</a></p>\n</section>" ),
            "<p><a href='text/one.xhtml#p2'>two</a> <a href='text/one.xhtml#p3'>three</a> <a href='text/two.xhtml#p3'>own</a></p>" );
        var original = Files( session );
        var source = Source( session, First );

        var move = await session.MoveBlocksAsync( First,
            source,
            source.IndexOf( "wo <a", StringComparison.Ordinal ),
            source.IndexOf( "hree</p>\n<p id='p4'", StringComparison.Ordinal ),
            1,
            ct: TestContext.Current.CancellationToken );

        Assert.Equal( "\n<p id='p1'>One <a href='two.xhtml#p3-1'>three</a></p>\n<p id='p4' aria-labelledby='p1'>Four</p>\n", BodyOf( session, First ) );
        Assert.Equal( "\n<section id='ch2'>\n<p id='p2'>Two <a href='one.xhtml#p1'>one</a> <a href='#p3-1'>three</a></p>\n<p id='p3-1' aria-describedby='p2'>Three</p>\n<p id='p3'>Own <a href='#p3'>self</a> <a href='#p3-1'>other</a> <a href='one.xhtml'>first</a></p>\n</section>\n",
            BodyOf( session, Second ) );
        Assert.Equal( [ "text/two.xhtml#p2", "text/two.xhtml#p3-1", "text/two.xhtml#p3" ], Links( session, Third ).Where( link => link.Contains( '#' ) ) );
        Assert.StartsWith( "<p id='p2'>", Source( session, Second )[ move.To.Start.. ], StringComparison.Ordinal );
        Assert.Equal( [ First, Second, Third ], session.Project.After!.Documents.Select( document => document.Path ) );
        await CheckUndo( session, original );
    }

    [ Fact( DisplayName = "Moving a block to a document in another folder keeps its images, its style URLs, its language, its namespace prefixes and what the manifest states about its content" ) ]
    public async Task MovesBlocksToAnotherFolder()
    {
        var session = await NovelSession( Chapter( "<p>One</p>" ),
            Chapter( DrawingMarkup + "\n" + FormulaMarkup + "\n<p epub:type='epigraph' style=\"background: url('../images/pic.png')\"><img src='../images/pic.png' alt=''/> <a href='https://example.org/a.html'>web</a></p>",
                htmlAttributes: EpubPrefix + " xml:lang='sr'" ),
            "<p>Three</p>",
            statements: "svg mathml" );
        var original = Files( session );
        var source = Source( session, Second );

        await session.MoveBlocksAsync( Second, source, source.IndexOf( "<mi>", StringComparison.Ordinal ), source.IndexOf( "<img", StringComparison.Ordinal ), 1, ct: TestContext.Current.CancellationToken );

        Assert.Equal( "\n" + DrawingMarkup + "\n", BodyOf( session, Second ) );
        Assert.Equal( "\n<p xml:lang=\"sr\" lang=\"sr\"" + FormulaMarkup[ 2.. ] + "\n<p xml:lang=\"sr\" lang=\"sr\" epub:type='epigraph' style=\"background: url('images/pic.png')\"><img src='images/pic.png' alt=''/> <a href='https://example.org/a.html'>web</a></p>\n<p>Three</p>\n",
            BodyOf( session, Third ) );
        Assert.StartsWith( "<html xmlns:epub=\"http://www.idpf.org/2007/ops\" ", Source( session, Third ), StringComparison.Ordinal );
        var items = XDocument.Parse( Source( session, "package.opf" ) )
            .Descendants()
            .Where( element => element.Name.LocalName == "item" )
            .ToDictionary( element => ( string ) element.Attribute( "id" )!, element => ( string? ) element.Attribute( "properties" ) );
        Assert.Equal( ( "svg", "mathml" ), ( items[ "two" ], items[ "three" ] ) );
        await CheckUndo( session, original );
    }

    [ Fact( DisplayName = "Moving a block to the previous document puts it last there, and a caret between two blocks takes the one that ends at it" ) ]
    public async Task MovesBlockBack()
    {
        var session = await NovelSession( Chapter( "<section>\n  <p id='a'>A</p>\n</section>" ), Chapter( "<p id='b'>B</p><p id='c'>C</p>" ) );
        var source = Source( session, Second );
        await session.MoveBlocksAsync( Second, source, source.IndexOf( "<p id='c'", StringComparison.Ordinal ), source.IndexOf( "<p id='c'", StringComparison.Ordinal ), - 1, ct: TestContext.Current.CancellationToken );
        Assert.Equal( "\n<section>\n  <p id='a'>A</p>\n<p id='c'>C</p>\n</section>\n", BodyOf( session, First ) );
        Assert.Equal( "\n<p id='b'>B</p>\n", BodyOf( session, Second ) );
    }

    [ Fact( DisplayName = "A chapter wrapped in one section splits between the blocks of the section, and both parts keep it" ) ]
    public async Task SplitsInsideTheSection()
    {
        var session = await NovelSession( Chapter( "<section id='ch1' class='chapter'>\n<p id='p1'>One <a href='#p2'>two</a></p>\n<p id='p2'>Two <a href='#p1'>one</a> <a href='#ch1'>chapter</a></p>\n</section>" ), Chapter( "<p>Two</p>" ), "<p><a href='text/one.xhtml#ch1'>chapter</a></p>" );
        var source = Source( session, First );
        var created = await session.SplitDocumentAsync( First, source, source.IndexOf( "<p id='p2'", StringComparison.Ordinal ), "one-2.xhtml", ct: TestContext.Current.CancellationToken );
        Assert.Equal( "\n<section id='ch1' class='chapter'>\n<p id='p1'>One <a href='one-2.xhtml#p2'>two</a></p>\n</section>\n", BodyOf( session, First ) );
        Assert.Equal( "\n<section id='ch1' class='chapter'><p id='p2'>Two <a href='one.xhtml#p1'>one</a> <a href='one.xhtml#ch1'>chapter</a></p>\n</section>\n", BodyOf( session, created ) );
        Assert.Equal( [ First, created, Second, Third ], session.Project.After!.Documents.Select( document => document.Path ) );
        Assert.Contains( "text/one.xhtml#ch1", Links( session, Third ) );
    }

    [ Fact( DisplayName = "Merging and moving blocks refuse what would lose or change content, state the reason and leave the book as it is" ) ]
    public async Task RefusesUnsafeMoves()
    {
        await Refused( Chapter( "<p>One</p>" ), Chapter( "<p>Two</p>" ), session => session.MergeWithNextAsync( Third ), EpubNavigationErrors.TheDocumentIsTheLast, Third );
        await Refused( Chapter( "<p>One</p><p>More</p>" ), Chapter( "<p>Two</p>" ), session => MoveFirstBlock( session, First, - 1 ), EpubNavigationErrors.TheDocumentIsTheFirst, First );
        await Refused( Chapter( "<p>One</p>" ), Chapter( "<p>Two</p>" ), session => session.MergeWithNextAsync( "nav.xhtml" ), EpubNavigationErrors.TheDocumentIsNotInTheSpine, "nav.xhtml" );
        await Refused( Chapter( "<p>One</p>" ), Chapter( "<p>Two</p>" ), session => MoveFirstBlock( session, First, 1 ), EpubNavigationErrors.TheDocumentNeedsABlock, First );
        await Refused( Chapter( "" ), Chapter( "<p>Two</p>" ), session => session.MoveBlocksAsync( First, Source( session, First ), 0, 0, 1 ), EpubNavigationErrors.SelectTheBlocksToMove );
        await Refused( Chapter( "<p>One</p>" ).Replace( "body", "frameset", StringComparison.Ordinal ), Chapter( "<p>Two</p>" ), session => session.MergeWithNextAsync( First ), EpubNavigationErrors.TheDocumentHasNoBody, First );
        await Refused( Chapter( "<p>One</p>" ), Chapter( "<p>Two</p>", head: "<link rel='stylesheet' href='../other.css'/>" ), session => session.MergeWithNextAsync( First ), EpubNavigationErrors.TheDocumentLacksWhatTheContentUses, First, "other.css", Second );
        await Refused( Chapter( "<p>One</p>" ), Chapter( "<p>Two</p>", head: "<style>p { color: red; }</style>" ), session => session.MergeWithNextAsync( First ), EpubNavigationErrors.TheDocumentLacksWhatTheContentUses, First, "<style>", Second );
        await Refused( Chapter( "<p>One</p>", htmlAttributes: " xmlns:x='urn:one'" ), Chapter( "<p x:kind='a'>Two</p>", htmlAttributes: " xmlns:x='urn:two'" ), session => session.MergeWithNextAsync( First ), EpubNavigationErrors.TheDocumentsUseAPrefixDifferently, "x", First );
        var stale = await NovelSession( Chapter( "<p>One</p><p>More</p>" ), Chapter( "<p>Two</p>" ) );
        var error = await Assert.ThrowsAsync<BookOperationRefusedException>( () => stale.MoveBlocksAsync( First, "earlier source", 0, 0, 1, ct: TestContext.Current.CancellationToken ) );
        Assert.Equal( EpubNavigationErrors.TheFilesChangedBeforeTheOperationWasApplied, error.Message );
        Assert.False( stale.CanUndo );
        return;

        static Task MoveFirstBlock( EditingSession session, string path, int direction )
        {
            var source = Source( session, path );
            var caret = source.IndexOf( "<p>", StringComparison.Ordinal ) + 4;
            return session.MoveBlocksAsync( path, source, caret, caret, direction );
        }

        static async Task Refused( string one, string two, Func<EditingSession, Task> operation, string message, params object[] arguments )
        {
            var session = await NovelSession( one, two );
            var original = Files( session );
            var error = await Assert.ThrowsAsync<InvalidDataException>( () => operation( session ) );
            Assert.Equal( ErrorText.Format( message, arguments ), error.Message );
            Assert.False( session.CanUndo );
            Assert.Equal( original, Files( session ) );
        }
    }

    [ Fact( DisplayName = "Content with a media overlay moves only to a document with the same overlay" ) ]
    public async Task KeepsMediaOverlays()
    {
        var session = await NovelSession( Chapter( "<p>One</p>" ), Chapter( "<p>Two</p>" ), overlay: " media-overlay='pic'" );
        var error = await Assert.ThrowsAsync<InvalidDataException>( () => session.MergeWithNextAsync( First, ct: TestContext.Current.CancellationToken ) );
        Assert.Equal( ErrorText.Format( EpubNavigationErrors.TheDocumentHasAMediaOverlay, Second ), error.Message );
    }

    [ Fact( DisplayName = "Merging includes valid drafts of both documents and keeps them as their own Undo step" ) ]
    public async Task MergesDrafts()
    {
        var session = await NovelSession( Chapter( "<p>One</p>" ), Chapter( "<p>Two</p>" ) );
        foreach ( var path in new[] { First, Second } )
        {
            var buffer = session.Open( BookSide.Revision, path );
            session.UpdateDraft( buffer, buffer.Draft.Replace( "</p>", " drafted</p>", StringComparison.Ordinal ) );
        }

        await session.MergeWithNextAsync( First, ct: TestContext.Current.CancellationToken );
        Assert.Equal( "\n<p>One drafted</p>\n<p id=\"chapter-1\">Two drafted</p>\n", BodyOf( session, First ) );
        Assert.False( session.HasDrafts );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.Equal( ( "\n<p>One drafted</p>\n", "\n<p>Two drafted</p>\n" ), ( BodyOf( session, First ), BodyOf( session, Second ) ) );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.Equal( ( "\n<p>One</p>\n", "\n<p>Two</p>\n" ), ( BodyOf( session, First ), BodyOf( session, Second ) ) );
    }

    private static string Chapter( string body, string bodyAttributes = "", string htmlAttributes = "", string head = "<link rel='stylesheet' href='../style.css'/>" ) =>
        $"<html xmlns='http://www.w3.org/1999/xhtml'{htmlAttributes}><head><title>Chapter</title>{head}</head><body{bodyAttributes}>\n{body}\n</body></html>";

    /// <summary>Two chapters in a folder and a third document beside it, with a navigation document, a guide, stylesheets and an image.</summary>
    private static async Task<EditingSession> NovelSession( string one, string two, string three = "<p id='n1'>Note.</p>", string version = "3.0", string? statements = null, string overlay = "" ) => new( new()
    {
        After = await EpubBook( "novel.epub",
            "package.opf",
            new Dictionary<string, string>
            {
                [ "package.opf" ] = $"<package xmlns='http://www.idpf.org/2007/opf' version='{version}'><metadata/><manifest><item id='nav' href='nav.xhtml' media-type='application/xhtml+xml' properties='nav'/><item id='one' href='text/one.xhtml' media-type='application/xhtml+xml'/><item id='two' href='text/two.xhtml' media-type='application/xhtml+xml'{( statements is null ? "" : $" properties='{statements}'" )}{overlay}/><item id='three' href='three.xhtml' media-type='application/xhtml+xml'/><item id='style' href='style.css' media-type='text/css'/><item id='other' href='other.css' media-type='text/css'/><item id='pic' href='images/pic.png' media-type='image/png'/></manifest><spine><itemref idref='one'/><itemref idref='two'/><itemref idref='three'/></spine><guide><reference type='text' title='Two' href='text/two.xhtml'/></guide></package>",
                [ "nav.xhtml" ] = $"<html xmlns='http://www.w3.org/1999/xhtml'{EpubPrefix}><head><title>Contents</title></head><body><nav epub:type='toc'><ol><li><a href='text/one.xhtml'>One</a></li><li><a href='text/two.xhtml'>Two</a></li><li><a href='text/two.xhtml#note'>Note</a></li><li><a href='three.xhtml'>Three</a></li></ol></nav></body></html>",
                [ First ] = one,
                [ Second ] = two,
                [ Third ] = Chapter( three, head: "<link rel='stylesheet' href='style.css'/>" ),
                [ "style.css" ] = "p { margin: 0; }",
                [ "other.css" ] = "p { color: red; }",
                [ "images/pic.png" ] = "image"
            } )
    } );

    private static Dictionary<string, string> Files( EditingSession session ) => session.Project.After!.Resources.ToDictionary( pair => pair.Key, pair => Book.Decode( pair.Value ) );

    private static string Source( EditingSession session, string path ) => session.Project.After!.GetResourceSource( path );

    private static string BodyOf( EditingSession session, string path )
    {
        var source = Source( session, path );
        return source[ ( source.IndexOf( '>', source.IndexOf( "<body", StringComparison.Ordinal ) ) + 1 )..source.LastIndexOf( "</body>", StringComparison.Ordinal ) ];
    }

    private static IEnumerable<string> Links( EditingSession session, string path ) => XDocument.Parse( Source( session, path ) ).Descendants().Attributes( "href" ).Select( attribute => attribute.Value );

    private static async Task CheckUndo( EditingSession session, Dictionary<string, string> original )
    {
        var changed = Files( session );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.Equal( original, Files( session ) );
        Assert.False( session.CanUndo );
        await session.RedoAsync( ct: TestContext.Current.CancellationToken );
        Assert.Equal( changed, Files( session ) );
    }
}
