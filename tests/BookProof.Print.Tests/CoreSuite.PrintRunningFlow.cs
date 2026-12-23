using Vipl.BookProof.Print;
using Xunit;

namespace Vipl.BookProof.Tests;
// How the layer of headers and footers is laid out (#459), which decides whether a long book can be printed (#417).
public sealed partial class CoreSuite
{
    // Issue #417 ("deterministic incremental/cancellable rendering", the measurement of long books): one box out of the flow
    // anywhere in the layer makes the engine look at every page again for each page it breaks, so 3,500 pages took more than two
    // minutes instead of seconds. The check is of what causes it, because a check of the time would depend on the machine.
    [ Fact( DisplayName = "The layer of headers and footers holds nothing out of the flow, which would make the layout of a long book grow with the square of its pages" ) ]
    public void RunningLayerStaysInTheFlow()
    {
        var page = PrintPageStyle.Resolve( PrintProfileStating( ( "paper", "A6" ) ), PrintAuthorStyle.None, ImmutableArray.CreateBuilder<PrintFinding>() );
        var layer = PrintRunningOverlay.Style( page )
            + PrintRunningOverlay.Xhtml( [ new( "1", "Zaglavlje", "Podnožje" ), new( "2", "", "Podnožje" ) ], [ 0, 1 ], page, RunningSettings(), "sr-Latn" );
        Assert.Contains( "Zaglavlje", layer, StringComparison.Ordinal );
        Assert.DoesNotMatch( @"\b(position|float)\s*:", layer );
    }

    // Issue #459 ("header/footer presets/templates", footers at the stated offset from the text) and #590 (a page may leave out its
    // header): the footer stands after the header in the flow, so a page without a header must not move its footer.
    [ Fact( DisplayName = "The footer stands at the same height on a page with a header and on one without" ) ]
    public async Task FooterIgnoresHeader()
    {
        var ( book, title ) = await RunningBookAsync();
        var print = await PrintOnA6( book, PrintProfileStating( ( "pageMap", "first header =" ) ) );
        Assert.True( print.Layout.Pages[ 0 ].Running is { Header: "", Footer: "1" } && print.Layout.Pages[ 1 ].Running.Header == title, "The first page has a header, or the second has none" );
        var ( without, with ) = ( RunningLine( print, "1" ), RunningLine( print, "2", 1 ) );
        Assert.Equal( without.Top, with.Top, PrintMeasureTolerance );
        Assert.Equal( without.Bottom, with.Bottom, PrintMeasureTolerance );
    }
}
