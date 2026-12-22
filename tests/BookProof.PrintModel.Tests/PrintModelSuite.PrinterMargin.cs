using Xunit;

namespace Vipl.BookProof.PrintModel.Tests;

/// <summary>Issue #416 (margin presets, mirrored book margins, gutter and page setup): margins against the edge a printer cannot print.</summary>
public sealed partial class PrintModelSuite
{
    // #416: "printer hard margins"; "zero/borderless (only if hardware supports or PDF output)"; "separate PDF page size and
    // physical printer limits"; "no silent clamping"; "printer capability warning". The guides name margins narrower than the
    // edge the profile's printer cannot print and leave the text area where the margins put it. A printer without such an
    // edge keeps borderless margins, and margins that leave no text or pass the trim keep the problem they already had.
    [ Theory( DisplayName = "The page guides warn about text in the edge the printer cannot print, on the page it happens on, and only when it can lose text" ) ]
    [ InlineData( "borderless", 3, 0, true, true ) ]
    [ InlineData( "borderless", 0, 0, false, false ) ]
    [ InlineData( "narrow", 3, 0, false, false ) ]
    [ InlineData( "metric-5", 5, 0, false, false ) ]
    [ InlineData( "metric-5", 6, 0, true, true ) ]
    [ InlineData( "narrow", 3, - 12, false, true ) ]
    public void WarnsAboutPrinterMargin( string margin, int hardMargin, int shift, bool onOddPage, bool onEvenPage )
    {
        var profile = PrintProfileStating( ( "margin", margin ), ( "hardMargin", hardMargin ), ( "oddEven", shift ) );
        foreach ( var ( page, warned ) in new[] { ( 0, onOddPage ), ( 1, onEvenPage ) } )
        {
            var guides = PrintPreviewGuides.ForPage( profile, page, PrintA5Width, PrintA5Height );
            Assert.Equal( warned ? [ PrintGuideProblem.TextAreaInPrinterMargin ] : [], guides.Problems );
            var margins = PrintMargins.ForPage( PrintMargins.Find( margin )!, profile, page == 0 );
            Assert.Equal( guides.Trim.Inset( margins.Left, margins.Top, margins.Right, margins.Bottom ), guides.Text );
        }
    }

    // #416: "Validate positive printable content region, show meaningful warnings". One cause is named once: text shifted past
    // the trim or margins that leave no text say more than the printer's edge would.
    [ Theory( DisplayName = "Margins that leave no text or pass the trim are not also reported as text in the printer's edge" ) ]
    [ InlineData( "custom:0,80000,0,80000", 0, PrintGuideProblem.TextAreaIsEmpty ) ]
    [ InlineData( "metric-5", 15, PrintGuideProblem.TextAreaOutsideTrim ) ]
    public void NamesOneMarginProblem( string margin, int shift, PrintGuideProblem expected ) =>
        Assert.Equal( [ expected ], PrintPreviewGuides.ForPage( PrintProfileStating( ( "margin", margin ), ( "oddEven", shift ) ), 0, PrintA5Width, PrintA5Height ).Problems );
}
