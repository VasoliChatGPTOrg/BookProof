using Vipl.BookProof.Core;
using Xunit;

namespace Vipl.BookProof.EpubNavigation.Tests;

// #463: "resource references and invalid links" of the Structure workspace, and "Test … invalid refs and draft preservation".
public sealed partial class EpubNavigationSuite
{
    private const string LinkingChapter = """
        <p id='p1'><a href='two.xhtml'>Two</a> <a href='two.xhtml#p2'>its words</a> <a href='two.xhtml#gone'>lost place</a> <a href='lost.xhtml#p1'>lost file</a></p>
        <p><a href='#p1'>here</a> <a href='#nowhere'>nowhere</a> <a href='https://example.org/two.xhtml'>web</a> <a href='//example.org/'>web</a></p>
        <p><img src='../images/pic.png' alt=''/> <img src='data:image/png;base64,AAAA' alt=''/> <img src='../images/pic.png#xywh=0,0,10,10' alt=''/></p>
        """;

    [ Fact( DisplayName = "The references of a book name the file and the element they lead to, and the broken ones say what is missing" ) ]
    public async Task ReferencesOfABook()
    {
        var session = await NovelSession( Chapter( LinkingChapter ), Chapter( "<p id='p2'>Words</p>" ) );
        var book = session.Project.After!;
        var references = BookReferences.Read( book, ct: TestContext.Current.CancellationToken ).All;

        Assert.All( references, reference => Assert.Equal( reference.Value, book.GetResourceSource( reference.From ).Substring( reference.Start, reference.Length ) ) );
        Assert.Equal<( string, string, string?, BrokenReference? )>( [
                ( "../style.css", "style.css", null, null ),
                ( "two.xhtml", Second, null, null ),
                ( "two.xhtml#p2", Second, "p2", null ),
                ( "two.xhtml#gone", Second, "gone", BrokenReference.Element ),
                ( "lost.xhtml#p1", "text/lost.xhtml", "p1", BrokenReference.File ),
                ( "#nowhere", First, "nowhere", BrokenReference.Element ),
                ( "../images/pic.png", "images/pic.png", null, null ),
                ( "../images/pic.png#xywh=0,0,10,10", "images/pic.png", null, null )
            ],
            references.Where( reference => reference.From == First ).Select( reference => ( reference.Value, reference.Target, reference.ElementId, reference.Broken ) ) );
        Assert.DoesNotContain( references, reference => reference.From == book.PackagePath );
        Assert.Equal( [ First, Second, Second, Third ], references.Where( reference => reference.From == "nav.xhtml" ).Select( reference => reference.Target ) );
        Assert.Equal( BrokenReference.Element, references.Single( reference => reference is { From: "nav.xhtml", ElementId: "note" } ).Broken );
    }

    [ Fact( DisplayName = "Stylesheets name their files too, and a reference that no path can follow names itself" ) ]
    public async Task ReferencesOfAStylesheet()
    {
        var session = await NovelSession( Chapter( "<p><a href='../../outside.xhtml'>Outside</a></p>", head: "" ), Chapter( "<p>Two</p>" ) );
        session.Open( BookSide.Revision, "style.css" ).Update( "@import 'other.css';\np { background: url( \"images/pic.png\" ) }\nq { background: url(lost.png) }" );
        var references = BookReferences.Read( await session.ReadRevisionAsync( ct: TestContext.Current.CancellationToken ), ct: TestContext.Current.CancellationToken ).All;

        Assert.Equal<( string, BrokenReference? )>( [ ( "images/pic.png", null ), ( "lost.png", BrokenReference.File ), ( "other.css", null ) ],
            references.Where( reference => reference.From == "style.css" ).Select( reference => ( reference.Target, reference.Broken ) ) );
        Assert.Equal( ( "../../outside.xhtml", BrokenReference.File ), references.Where( reference => reference.From == First ).Select( reference => ( reference.Target, reference.Broken!.Value ) ).Single() );
    }

    [ Fact( DisplayName = "The references follow a draft: only its file is read again, and a link into a changed file is checked anew" ) ]
    public async Task ReferencesFollowADraft()
    {
        var session = await NovelSession( Chapter( LinkingChapter ), Chapter( "<p id='p2'>Words</p>" ) );
        var before = BookReferences.Read( session.Project.After!, ct: TestContext.Current.CancellationToken );
        var buffer = session.Open( BookSide.Revision, Second );
        buffer.Update( buffer.Draft.Replace( "id='p2'", "id='gone'", StringComparison.Ordinal ) );
        var after = BookReferences.Read( await session.ReadRevisionAsync( ct: TestContext.Current.CancellationToken ), before, TestContext.Current.CancellationToken );

        Assert.Equal<( string, BrokenReference? )>( [ ( "two.xhtml#p2", BrokenReference.Element ), ( "two.xhtml#gone", null ) ],
            after.All.Where( reference => reference is { From: First, Target: Second, ElementId: not null } ).Select( reference => ( reference.Value, reference.Broken ) ) );
        Assert.Contains( "id='p2'", Source( session, Second ), StringComparison.Ordinal );

        buffer.Update( "<html" );
        var invalid = BookReferences.Read( await session.ReadRevisionAsync( ct: TestContext.Current.CancellationToken ), after, TestContext.Current.CancellationToken );
        Assert.Equal( after.All, invalid.All );
        Assert.Equal( "<html", buffer.Draft );
    }
}
