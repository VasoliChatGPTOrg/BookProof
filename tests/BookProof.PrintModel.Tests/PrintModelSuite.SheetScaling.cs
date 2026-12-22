using Xunit;

namespace Vipl.BookProof.PrintModel.Tests;

/// <summary>Issue #419 (imposition): the "actual size/fit policy", which scales pages to their sheet only for a profile that asks for it.</summary>
public sealed partial class PrintModelSuite
{
    // #419: "actual size/fit policy"; "no undocumented scaling". Two A5 pages need 296 × 210 mm and landscape A4 with the
    // default printer margins of 3 mm prints 291 × 204 mm. At actual size, the default, that stays the problem #462 made it.
    // A profile that asks for it has the same sheets with the pages scaled by the smaller ratio, 204 to 210. A page smaller
    // than its sheet grows by the same rule, and a book without pages has nothing to scale.
    [ Fact( DisplayName = "Pages keep their size on a sheet too small for them unless the profile asks for pages that fit it, which shrinks or enlarges them evenly" ) ]
    public void FitsPagesOnlyWhenAsked()
    {
        var actual = PrintPlan( 6, ( "imposition", "booklet" ) );
        Assert.Equal( PrintSheetScale.ActualSize, actual.Scale );
        Assert.Equal( [ PrintImpositionProblem.PagesDoNotFitSheet ], actual.Problems );

        var fitted = PrintPlan( 6, ( "imposition", "booklet" ), ( "sheetScale", "fit" ) );
        Assert.Empty( fitted.Problems );
        Assert.Equal( new( 204_000, 210_000 ), fitted.Scale );
        Assert.Equal( PrintSides( actual ), PrintSides( fitted ) );

        // The pages fill the printable height to the micrometre, which a rounded factor would miss; the width is rounded down,
        // and the two pages still meet at the fold and stand centred.
        var ( left, right ) = ( fitted.Trim( fitted.Sides[ 0 ], 0, PrintA5Width, PrintA5Height ), fitted.Trim( fitted.Sides[ 0 ], 1, PrintA5Width, PrintA5Height ) );
        Assert.Equal( new PrintBox( 4_729, 3_000, 143_771, 204_000 ), left );
        Assert.Equal( left with
        {
            Left = left.Left + left.Width
        }, right );

        var enlarged = PrintImpositionPlan.Create( 1, 105_000, 148_000, PrintImpositionSettings.Read( PrintProfileStating( ( "sheetOrientation", "portrait" ), ( "sheetScale", "fit" ) ) ) );
        Assert.Equal( new( 204_000, 105_000 ), enlarged.Scale );
        Assert.Empty( enlarged.Problems );
        Assert.Equal( PrintSheetScale.ActualSize, PrintImpositionPlan.Create( 0, 0, 0, PrintImpositionSettings.Read( PrintProfileStating( ( "sheetScale", "fit" ) ) ) ).Scale );
    }

    // #419: "sheet fit/printable bounds"; "creep compensation"; "optional bleed"; "asymmetric printer offset/calibration
    // settings". Whatever the profile puts on the sheet, every fitted page with its bleed is printed inside the printable
    // area on both sides. The creep is a length of paper, so it is not scaled with the pages.
    [ Theory( DisplayName = "Fitted pages with bleed, creep, marks and printer offsets are printed inside the printable area on every side of every imposition" ) ]
    [ InlineData( "sequential" ) ]
    [ InlineData( "2-up" ) ]
    [ InlineData( "n-up" ) ]
    [ InlineData( "booklet" ) ]
    [ InlineData( "signature-16" ) ]
    public void KeepsFittedPagesPrintable( string imposition )
    {
        ( string Key, object Value )[] stated =
        [
            ( "imposition", imposition ),
            ( "sheetScale", "fit" ),
            ( "bleed", 3m ),
            ( "creep", 2m ),
            ( "hardMargin", 5m ),
            ( "cropMarks", true ),
            ( "frontOffsetX", 1.5m ),
            ( "backOffsetY", - 2m )
        ];
        foreach ( var orientation in new[] { "portrait", "landscape" } )
        {
            var plan = PrintPlan( 24, [ .. stated, ( "sheetOrientation", orientation ) ] );
            Assert.Empty( plan.Problems );
            Assert.All( Enumerable.Range( 0, plan.Sides.Length ), side => Assert.Empty( PrintPreviewGuides.ForSide( plan, side, PrintA5Width, PrintA5Height ).Problems ) );
            if ( !plan.Settings.Folds )
                continue;

            var signature = plan.Sides.Where( side => side is { Back: false, Signature: 0 } ).ToArray();
            Assert.Equal( 2_000, plan.Place( signature[ ^ 1 ], 0, PrintA5Width, PrintA5Height ).LeftMicrometers - plan.Place( signature[ 0 ], 0, PrintA5Width, PrintA5Height ).LeftMicrometers );
        }
    }

    // #419: "sheet fit/printable bounds"; "no physical printer assumption". A sheet without a printable area has no scale at
    // which a page fits it: that is the named problem, never pages scaled to nothing.
    [ Theory( DisplayName = "A sheet whose printer margins, offsets or marks leave no room is a problem for fitted pages, not a scale" ) ]
    [ InlineData( 25, 0, false ) ]
    [ InlineData( 20, 5, false ) ]
    [ InlineData( 18, 0, true ) ]
    public void RefusesSheetWithoutRoom( int hardMargin, int offset, bool cropMarks )
    {
        var plan = PrintPlan( 2, ( "sheetPaper", "custom:50000x50000" ), ( "sheetScale", "fit" ), ( "hardMargin", hardMargin ), ( "frontOffsetX", offset ), ( "cropMarks", cropMarks ) );
        Assert.Equal( [ PrintImpositionProblem.PagesDoNotFitSheet ], plan.Problems );
    }
}
