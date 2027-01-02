using Xunit;

namespace Vipl.BookProof.PrintModel.Tests;

// Issue #757 ("ruler units") and #418 ("fit/actual size, rulers"): the rulers of the print preview count in the unit of the profile,
// and their marks stay apart at every scale of the preview.
public sealed partial class PrintModelSuite
{
    public static TheoryData<PaperUnit, int, decimal, int> RulerDivisions =>
    [
        ( PaperUnit.Millimeter, 100, 20, 20 ),
        ( PaperUnit.Millimeter, 10, 200, 20 ),
        ( PaperUnit.Centimeter, 100, 2, 20 ),
        ( PaperUnit.Inch, 100, .5m, 8 ),
        ( PaperUnit.Inch, 25, 2, 8 ),
        ( PaperUnit.Point, 100, 50, 10 ),
        ( PaperUnit.Pica, 100, 5, 20 )
    ];

    [ Theory( DisplayName = "A ruler numbers its marks as far apart as they can be read at the scale" ) ]
    [ MemberData( nameof( RulerDivisions ) ) ]
    public void DividesRuler( PaperUnit unit, int percent, decimal numbered, int parts ) =>
        Assert.Equal( new PrintRulerScale( unit, numbered, parts ), PrintRulerScale.Create( unit, RulerPixels( percent ) ) );

    [ Fact( DisplayName = "The marks of a ruler keep their distance on screen in every unit between the smallest and the largest scale" ) ]
    public void KeepsRulerMarksApart()
    {
        foreach ( var unit in Enum.GetValues<PaperUnit>() )
        {
            for ( var percent = PrintPreviewScale.MinimumPercent; percent <= PrintPreviewScale.MaximumPercent; percent += 7 )
            {
                var pixels = RulerPixels( ( double ) percent );
                var scale = PrintRulerScale.Create( unit, pixels );
                var numbered = PaperUnits.ToMicrometers( scale.Numbered, unit ) * pixels;
                Assert.True( numbered >= PrintRulerScale.NumberedPixels && numbered / scale.Parts >= PrintRulerScale.MarkPixels && scale.Parts > 1,
                    $"{scale} at {percent} %: {numbered} pixels" );
            }
        }
    }

    [ Fact( DisplayName = "A ruler has the marks of the part in view, the numbered and the halfway ones among them" ) ]
    public void MarksPartOfRuler()
    {
        PrintRulerScale scale = new( PaperUnit.Inch, 1, 4 );
        PrintRulerMark[] expected =
        [
            new( .75m, 19_050, PrintRulerMarkKind.Other ),
            new( 1, 25_400, PrintRulerMarkKind.Numbered ),
            new( 1.25m, 31_750, PrintRulerMarkKind.Other ),
            new( 1.5m, 38_100, PrintRulerMarkKind.Halfway )
        ];
        Assert.Equal( expected, scale.Marks( 12_701, 38_100 ) );
        Assert.Equal( new PrintRulerMark( 0, 0, PrintRulerMarkKind.Numbered ), Assert.Single( scale.Marks( 0, 6_000 ) ) );
    }

    private static double RulerPixels( double percent ) => PrintPreviewScale.PixelsPerPoint * percent / 100 / PrintArtifacts.MicrometersPerPoint;
}
