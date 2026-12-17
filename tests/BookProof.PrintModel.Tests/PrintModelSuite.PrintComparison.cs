using Xunit;

namespace Vipl.BookProof.PrintModel.Tests;

// The completion of the print preview (#591): the before and after comparison of two prints, sharp images at high zoom,
// the numbers a sheet that cannot be imposed is explained with.
public sealed partial class PrintModelSuite
{
    // Issue #591 ("Implement before/after print comparison"): two prints are compared page by page by the text the
    // engine laid out on each, so a page counts as changed exactly where its text or its existence differs, and the
    // print of the Revision is compared with the Original where the project has one, otherwise with the profile before
    // its last change.
    [ Fact( DisplayName = "A print comparison names the pages whose laid-out text differs or that one print lacks, and compares with the Original before an earlier profile" ) ]
    public void ComparesPages()
    {
        var same = PrintComparison.Create( [ "Alpha", "Beta" ], [ "Alpha", "Beta" ] );
        Assert.True( same is { Same: true, BeforePageCount: 2, AfterPageCount: 2 }
            && !same.Differs( 0 )
            && !same.Differs( 1 ), "Two prints of the same pages were said to differ" );
        // One word changed on the second page, which pushed a line onto a new third page.
        var grown = PrintComparison.Create( [ "Alpha", "Beta gamma" ], [ "Alpha", "Beta delta", "gamma" ] );
        Assert.True( grown.ChangedPages.SequenceEqual( [ 1, 2 ] )
            && !grown.Differs( 0 )
            && grown.Differs( 2 )
            && grown is { Same: false, BeforePageCount: 2, AfterPageCount: 3 },
            "A changed page and a page only the after print has were not both named: " + string.Join( ",", grown.ChangedPages ) );
        Assert.True( PrintComparison.Create( [ "Alpha", "Beta", "Gamma" ], [ "Alpha" ] ).ChangedPages.SequenceEqual( [ 1, 2 ] ), "Pages only the before print has were not named" );
        // Text is compared character for character: case, Unicode normalization and Cyrillic are never folded.
        Assert.True( PrintComparison.Create( [ "Ćirilica Ђ" ], [ "Ćirilica Ђ" ] ).Differs( 0 )
            && PrintComparison.Create( [ "abc" ], [ "ABC" ] ).Differs( 0 )
            && PrintComparison.Create( [ "Ђурђевдан" ], [ "Ђурђевдан" ] ).Same,
            "The comparison folded characters that print differently" );
        // A side of a sheet differs where one of its pages does; a blank place differs nowhere.
        Assert.True( !grown.Differs( new PrintSheetSide( 0, false, [ 0, null ], false, 0 ) )
            && grown.Differs( new PrintSheetSide( 0, true, [ null, 1 ], false, 0 ) ),
            "A sheet side did not differ exactly where one of its pages differs" );
        Assert.True( PrintComparison.BasisFor( true, true ) == PrintComparisonBasis.Original
            && PrintComparison.BasisFor( true, false ) == PrintComparisonBasis.Original
            && PrintComparison.BasisFor( false, true ) == PrintComparisonBasis.EarlierProfile
            && PrintComparison.BasisFor( false, false ) is null,
            "The print was not compared with the Original first and the earlier profile second, or something was compared with nothing" );
    }

    // Issue #591 ("high-zoom rerasterization"): beyond the preview's own resolution a zoomed unit is rendered again at a
    // resolution that serves the screen, in doubling steps so that each zoom step does not render again, but never past
    // the configured maximum or a pixel budget that bounds the memory of one image.
    [ Fact( DisplayName = "A zoomed print preview unit is rendered sharper in doubling steps up to the maximum resolution and the pixel budget" ) ]
    public void ScalesWithinPixelBudget()
    {
        Assert.True( Dpi( 75 ) == 110 && Dpi( 100 ) == 110, $"A scale the preview's own images serve was rendered again: {Dpi( 75 )}, {Dpi( 100 )}" );
        Assert.True( Dpi( 150 ) == 220
            && Dpi( 100, scaling: 2 ) == 220
            && Dpi( 300 ) == 440, "A zoomed unit, or one on a dense screen, was not rendered at the doubled resolution that serves it" );
        Assert.True( Dpi( 800 ) == 440 && Dpi( 300, maximum: 300 ) == 300, "The resolution went past the configured maximum" );
        // An A3 sheet side at 440 dpi would be 5143 x 7273 pixels; the budget brings it down and the preview's own resolution stays the floor.
        const double a3Width = 841.89, a3Height = 1190.55;
        var sheet = Dpi( 800, width: a3Width, height: a3Height );
        Assert.True( sheet is > 110 and < 440
            && sheet / 72.0 * a3Width * ( sheet / 72.0 ) * a3Height <= PrintPreviewScale.MaximumRasterPixels, "One image went past the pixel budget: " + sheet );
        Assert.True( Dpi( 800, width: 100_000, height: 100_000 ) == 110
            && PrintPreviewScale.RasterDpi( double.NaN, 1, 110, 440, 419.53, 595.28 ) == 110
            && Dpi( 10, maximum: 100 ) == 110,
            "A huge unit, an unknown scale or a maximum below the preview's resolution did not fall back to the preview's own images" );
        return;
        // The resolution of an A5 page, unless another size is given, for a preview of 110 dpi at a percentage of actual size.
        static int Dpi( decimal percent, double scaling = 1, int maximum = 440, double width = 419.53, double height = 595.28 ) => PrintPreviewScale.RasterDpi( PrintPreviewScale.PixelsPerPointAt( percent ), scaling, 110, maximum, width, height );
    }

    // Issue #591 ("review default unimposable-sheet message"): a sheet that cannot carry the pages is explained with
    // what the pages need and what the sheet offers, from the same arithmetic that decides the problem.
    [ Fact( DisplayName = "A sheet that cannot be imposed states what the pages need and what its printable area offers" ) ]
    public void ReportsImpositionLimits()
    {
        // Two A5 pages side by side on landscape A4 with the default 3 mm printer margin.
        var plan = PrintPlan( 8, ( "imposition", "booklet" ) );
        var fit = PrintSheetFit.Of( plan.Settings, PrintA5Width, PrintA5Height );
        Assert.True( fit is { PagesAcross: 2, NeededWidth: 296_000, NeededHeight: 210_000, PrintableWidth: 291_000, PrintableHeight: 204_000, Fits: false }
            && plan.Problems.Contains( PrintImpositionProblem.PagesDoNotFitSheet ),
            $"The fit of the booklet is not what its pages need against the printable area: {fit}" );
        var bled = PrintSheetFit.Of( PrintPlan( 8, ( "imposition", "booklet" ), ( "hardMargin", 0m ), ( "bleed", 3m ) ).Settings, PrintA5Width, PrintA5Height );
        var room = PrintSheetFit.Of( PrintPlan( 8, ( "imposition", "booklet" ), ( "hardMargin", 0m ), ( "bleed", 0m ) ).Settings, PrintA5Width, PrintA5Height );
        Assert.True( bled is { NeededWidth: 302_000, NeededHeight: 216_000, Fits: false }
            && room is { Fits: true }
            && PrintPlan( 8, ( "imposition", "booklet" ), ( "hardMargin", 0m ), ( "bleed", 0m ) ).Problems.IsEmpty,
            "The bleed was not added around the block, or a sheet that fits was refused" );
    }
}
