using Xunit;
using static Vipl.BookProof.PrintModel.PrintSettingValue;

namespace Vipl.BookProof.PrintModel.Tests;

// The binding edge of a book whose pages run from right to left (#618).
public sealed partial class PrintModelSuite
{
    // Issue #618 ("page-progression-direction="rtl" orders reading columns and page sheets from right to left"): the spine states
    // the edge a book is bound on as its CSS states the paper (#444), so a profile that states an edge keeps it, and a book that
    // states nothing else than the usual order is bound as before. The inspector names the package and not the CSS as the source.
    [ Fact( DisplayName = "A book whose pages run from right to left is bound on its right edge unless the profile states the edge" ) ]
    public async Task BindsByPageProgression()
    {
        var token = TestContext.Current.CancellationToken;
        var unstated = PrintProfileStating();
        var left = PrintProfileStating( ( "binding", "left" ) );
        var book = await ProgressingBook( "rtl" );
        var author = PrintAuthorStyle.Read( book, token );
        Assert.Equal( new AuthorPrintValue( Of( "right" ), PrintAuthorSource.PageProgression ), author.Find( "binding" ) );
        Assert.Empty( PrintSettingStatuses.StatedByBookCss( author ) );
        Assert.True( SettingStatus( unstated, "binding", author ) is { Kind: PrintSettingStatusKind.BookCss, BookCss.Source: PrintAuthorSource.PageProgression, Effective.Value.Text: "right" }
            && SettingStatus( left, "binding", author ) is { Kind: PrintSettingStatusKind.Profile, Overrides: true, Effective.Value.Text: "left", Inherited.Value.Text: "right" },
            "The inspector does not have the edge from the package, or a stated edge did not win over it" );

        var snapshot = BookSnapshot.Capture( book, token );
        Assert.True( PrintMargins.BoundRight( PrintMargins.ForBook( unstated, snapshot ) ), "The print of the book is not bound on its right edge" );
        Assert.Same( left, PrintMargins.ForBook( left, snapshot ) );
        foreach ( var progression in new[] { "ltr", "default", "" } )
        {
            var other = await ProgressingBook( progression );
            Assert.Null( PrintAuthorStyle.Read( other, token ).Find( "binding" ) );
            Assert.Same( unstated, PrintMargins.ForBook( unstated, BookSnapshot.Capture( other, token ) ) );
        }
    }

    // Issue #618 (the same line): the sheets of such a book carry their pages from the right, its spreads show the first page on
    // the left, and the guides the preview lays on a page are those of the edge the print has, not of the edge its profile leaves open.
    [ Fact( DisplayName = "The sheets, the spreads and the guides of a book whose pages run from right to left are those of its right edge" ) ]
    public async Task SheetsFollowPageProgression()
    {
        var snapshot = BookSnapshot.Capture( await ProgressingBook( "rtl" ), TestContext.Current.CancellationToken );
        Assert.Equal( "1F[2,1] 1B[4,3]R", PrintSides( Sheets( 4, "2-up" ) ) );
        Assert.Equal( "1F[1,8] 1B[7,2]R 2F[3,6] 2B[5,4]R", PrintSides( Sheets( 8, "booklet" ) ) );

        var sheets = Sheets( 5, "sequential" );
        Assert.Equal( "[1,-] [3,2] [5,4]", PrintSpreads( PrintPreviewPlan.Create( 5, sheets ), PrintPreviewArrangement.Facing, PrintPreviewSurface.Pages ) );
        const double pointsPerMicrometer = 72 / 25_400.0;
        var print = new PrintArtifacts( [ 1 ], [ 1 ], 5, PrintA5Width * pointsPerMicrometer, PrintA5Height * pointsPerMicrometer, sheets, [], [] );
        Assert.Equal( new PrintBox( 16_000, 18_000, 105_000, 170_000 ), PrintPreviewGuides.ForPage( print, PrintProfileStating(), 0 ).Text );
        Assert.Equal( new PrintBox( 27_000, 18_000, 105_000, 170_000 ), PrintPreviewGuides.ForPage( print, PrintProfileStating(), 1 ).Text );
        return;

        PrintImpositionPlan Sheets( int pages, string imposition ) => PrintImpositionPlan.Create( pages, PrintA5Width, PrintA5Height,
            PrintImpositionSettings.Read( PrintMargins.ForBook( PrintProfileStating( ( "imposition", imposition ) ), snapshot ) ) );
    }

    /// <summary>A book of one document whose spine states the given page progression, or none where it is empty.</summary>
    private static async Task<Book> ProgressingBook( string progression )
    {
        var stated = progression.Length == 0 ? "" : $" page-progression-direction='{progression}'";
        var bytes = await EpubBytes( "package.opf", new Dictionary<string, string>
        {
            [ "package.opf" ] = $"<package xmlns='http://www.idpf.org/2007/opf' version='3.0'><metadata/><manifest><item id='a' href='a.xhtml' media-type='application/xhtml+xml'/></manifest><spine{stated}><itemref idref='a'/></spine></package>",
            [ "a.xhtml" ] = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>A</title></head><body><p>Text</p></body></html>"
        } );
        return await Book.LoadBytesAsync( "pages.epub", bytes, ct: TestContext.Current.CancellationToken );
    }
}
