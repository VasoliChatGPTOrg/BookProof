using PeachDrawing.PDF;
using Vipl.BookProof.Core;
using Vipl.BookProof.PrintModel;
using Vipl.BookProof.TestFixtures;
using Xunit;

namespace Vipl.BookProof.Print.Contracts;

/// <summary>What a host gets from the print engine: one set of artifacts that its preview, its PDF export and its printed sheets share (#417).</summary>
public sealed class PrintArtifactSuite : BookFixtureSuite
{
    private const string Chapter = "chapter.xhtml", Committed = "Committed", Drafted = "Drafted";

    // Issue #417 ("use same layout artifact for preview, PDF and printer"): the pages a preview shows are the pages of the
    // exported PDF, every one of them stands on the printed sheets once and with the same text, and a part taken for an
    // output is those pages again. Nothing is laid out a second time on the way.
    [ Fact( DisplayName = "The preview's pages, the exported PDF, a part of it and the printed sheets hold the same pages of one layout" ) ]
    public async Task OneLayoutForEveryOutput()
    {
        var snapshot = BookSnapshot.Capture( await OpenBookAsync( 60 ), ct: TestContext.Current.CancellationToken );
        var print = await PrintEngine.RenderAsync( snapshot, PrintProfileStating( ( "paper", "A6" ), ( "imposition", "booklet" ), ( "header", "none" ), ( "footer", "none" ) ), TestContext.Current.CancellationToken );
        var shown = print.PageTexts.Select( Words ).ToArray();
        Assert.True( print.PageCount > 2 && shown.All( page => page.Length > 0 ), "The book does not fill several pages" );
        Assert.Equal( shown, PdfWords( print.PagesPdf ) );
        var part = await PrintEngine.TakeAsync( print, new( PrintPreviewSurface.Pages, [ 1, 2 ], [ 1, 2 ], [ 1, 2 ], print.PageCount ), TestContext.Current.CancellationToken );
        Assert.Equal( shown[ 1 .. 3 ], PdfWords( part ) );
        var sides = PdfWords( print.SheetsPdf );
        Assert.Equal( print.Sheets.Sides.Length, sides.Length );
        foreach ( var ( side, text ) in print.Sheets.Sides.Zip( sides ) )
        {
            Assert.Equal( side.Pages.OfType<int>().SelectMany( page => shown[ page ] ).Order( StringComparer.Ordinal ), text.Order( StringComparer.Ordinal ) );
        }
    }

    // Issue #417 ("Snapshot exact valid book revision/profile"): a print shows the revision and the profile it was asked
    // for. Neither an edit nor a profile change made after the snapshot reaches it, and asking again with the first
    // snapshot and profile gives the same bytes.
    [ Fact( DisplayName = "A print shows the revision and profile it was asked for, whatever is edited or stated afterwards" ) ]
    public async Task ExactRevisionAndProfile()
    {
        var session = Session( await OpenBookAsync( 1 ) );
        var buffer = session.Open( BookSide.Revision, Chapter );
        var committed = await session.CaptureRevisionWithDraftsAsync( ct: TestContext.Current.CancellationToken );
        var profile = PrintProfileStating( ( "paper", "A6" ) );
        var first = await PrintEngine.RenderAsync( committed, profile, TestContext.Current.CancellationToken );
        session.UpdateDraft( buffer, buffer.Draft.Replace( Committed, Drafted, StringComparison.Ordinal ) );
        var drafted = await PrintEngine.RenderAsync( await session.CaptureRevisionWithDraftsAsync( ct: TestContext.Current.CancellationToken ),
            PrintProfiles.Set( profile, "paper", PrintSettingValue.Of( "A5" ) ), TestContext.Current.CancellationToken );
        var again = await PrintEngine.RenderAsync( committed, profile, TestContext.Current.CancellationToken );
        Assert.Contains( Committed, first.PageTexts[ 0 ], StringComparison.Ordinal );
        Assert.Contains( Drafted, drafted.PageTexts[ 0 ], StringComparison.Ordinal );
        Assert.DoesNotContain( Committed, drafted.PageTexts[ 0 ], StringComparison.Ordinal );
        Assert.True( drafted.PageWidthPoints > first.PageWidthPoints, "The second print does not use the changed profile" );
        Assert.True( again.PagesPdf.SequenceEqual( first.PagesPdf ) && again.SheetsPdf.SequenceEqual( first.SheetsPdf ), "The first snapshot and profile print something else after the edit" );
    }

    // Issue #417 ("invalid drafts explicit choice/block"): a draft that is no valid document gives no snapshot to print, so
    // nothing prints in its place unasked. Printing the committed revision is a choice of its own, and it leaves the draft.
    [ Fact( DisplayName = "An invalid draft blocks the print of the drafts, and the committed revision prints only when it is asked for" ) ]
    public async Task InvalidDraftBlocks()
    {
        const string broken = "<html><body><p>" + Drafted;
        var book = await OpenBookAsync( 1 );
        var before = ResourceBytes( book );
        var session = Session( book );
        var buffer = session.Open( BookSide.Revision, Chapter );
        session.UpdateDraft( buffer, broken );
        await Assert.ThrowsAsync<BookOperationRefusedException>( () => session.CaptureRevisionWithDraftsAsync( ct: TestContext.Current.CancellationToken ) );
        var print = await PrintEngine.RenderAsync( BookSnapshot.Capture( book, ct: TestContext.Current.CancellationToken ), PrintProfileStating(), TestContext.Current.CancellationToken );
        Assert.Contains( Committed, print.PageTexts[ 0 ], StringComparison.Ordinal );
        Assert.True( buffer.Draft == broken && SameResources( book, before ), "Printing changed the invalid draft or the book" );
    }

    private static EditingSession Session( Book book ) => new( new()
    {
        After = book
    } );

    private static string[] Words( string text ) => text.Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries );

    private static string[][] PdfWords( ImmutableArray<byte> pdf )
    {
        var source = PdfPageSource.Open( [ .. pdf ] );
        return [ .. Enumerable.Range( 0, source.PageCount ).Select( page => Words( source.GetText( page ).Text ) ) ];
    }

    private static async Task<Book> OpenBookAsync( int paragraphs )
    {
        const string package = "book.opf";
        return await Book.LoadBytesAsync( "print-artifacts.epub",
            await EpubBytes( package,
                new Dictionary<string, string>
                {
                    [ package ] = "<package xmlns='http://www.idpf.org/2007/opf' version='3.0'><metadata xmlns:dc='http://purl.org/dc/elements/1.1/'><dc:language>en</dc:language></metadata>"
                        + $"<manifest><item id='chapter' href='{Chapter}' media-type='application/xhtml+xml'/></manifest><spine><itemref idref='chapter'/></spine></package>",
                    [ Chapter ] = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Artifacts</title></head><body>"
                        + string.Concat( Enumerable.Range( 1, paragraphs ).Select( number => $"<p>{Committed} {number}</p>" ) ) + "</body></html>"
                } ),
            ct: TestContext.Current.CancellationToken );
    }
}
