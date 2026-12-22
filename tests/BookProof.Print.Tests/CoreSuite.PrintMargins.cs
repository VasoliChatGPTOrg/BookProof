using Vipl.BookProof.Print;
using Xunit;

namespace Vipl.BookProof.Tests;
// The margins of a print (#416) as the engine lays the pages out.
public sealed partial class CoreSuite
{
    // Issue #416 ("exact values", "Normal (1 in each)", "zero/borderless"): the lines of the text run exactly from margin to
    // margin, borderless ones included. Until this test every book that states no margin of its body was printed with the
    // eight pixels a browser leaves around the body on a screen, 2.1 mm inside the stated margins, inside the guides of the
    // preview and beside the header. A margin the book's own CSS gives its body belongs to the book and still adds to them.
    [ Theory( DisplayName = "The lines of a print run exactly between the stated margins, and only a body margin the book states moves them further in" ) ]
    [ InlineData( "borderless", "", 0 ) ]
    [ InlineData( "narrow", "", 36 ) ]
    [ InlineData( "narrow", "body { margin: 0 10pt }", 46 ) ]
    public async Task PrintsExactMargins( string margin, string bodyCss, double edge )
    {
        var print = await PrintExactMargins( margin, bodyCss );
        Assert.Equal( edge, TextLeft( print, 0 ), PrintMeasureTolerance );
        Assert.Equal( 105 * 72 / 25.4 - edge, print.Layout.Pages[ 0 ].TextRuns.Max( run => run.Bounds.Left + run.Bounds.Width ), PrintMeasureTolerance );
        if ( bodyCss.Length == 0 )
        {
            Assert.Equal( PrintPagesText( ( await PrintExactMargins( margin, "body { margin: 0 }" ) ).Layout ), PrintPagesText( print.Layout ) );
        }
    }

    /// <summary>A6 pages of a book with a line at the left margin and one at the right margin, and no binding gutter.</summary>
    private static async Task<PrintOutput> PrintExactMargins( string margin, string bodyCss )
    {
        var book = await PrintBodyBook( "p { margin: 0; text-indent: 0; text-align: left } p.end { text-align: right }" + bodyCss, "", "<p>Levo</p><p class='end'>Desno</p>" );
        return await PrintOnA6( book, PrintProfileStating( ( "margin", margin ), ( "gutter", 0m ), ( "sourceCss", true ) ) );
    }

    private static double TextLeft( PrintOutput print, int page ) => print.Layout.Pages[ page ].TextRuns.Min( run => run.Bounds.Left );
}
