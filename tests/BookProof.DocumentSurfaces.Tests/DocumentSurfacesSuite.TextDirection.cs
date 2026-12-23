using Avalonia;
using Xunit;

namespace Vipl.BookProof.DocumentSurfaces.Tests;

public sealed partial class DocumentSurfacesSuite
{
    // Issue #618 (page-progression-direction="rtl" orders reading columns from the right; reading order unchanged): the first
    // column of a band is the rightmost one, the next block that overflows it goes to the column on its left, and a book whose
    // pages progress from the left keeps the first column on the left. Moved here from GuiSuite.RightToLeft (#667).
    [ Fact( DisplayName = "Reading columns of a book whose pages progress from the right start at the right and continue leftwards" ) ]
    public void OrdersColumnsByProgression()
    {
        var right = new ReadingColumns( 2, new( 0, 0, 220, 100 ), 20, 0, 0, true );
        var left = new ReadingColumns( 2, new( 0, 0, 220, 100 ), 20, 0, 0, false );
        Rect[] rtl = [ right.Place( 60 ), right.Place( 60 ) ];
        Rect[] ltr = [ left.Place( 60 ), left.Place( 60 ) ];
        Assert.True( rtl[ 0 ].X == 120 && rtl[ 1 ] is { X: 0, Y: 0 } && ltr[ 0 ].X == 0 && ltr[ 1 ] is { X: 120, Y: 0 },
            "The columns were not ordered by page progression: " + string.Join( ", ", rtl.Concat( ltr ) ) );
    }
}
