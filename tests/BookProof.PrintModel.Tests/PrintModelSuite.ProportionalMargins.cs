using Xunit;

namespace Vipl.BookProof.PrintModel.Tests;

/// <summary>Issue #416 (margin presets, mirrored book margins, gutter and page setup): margins that are proportions of the page, and a gutter along the top.</summary>
public sealed partial class PrintModelSuite
{
    // #416: "Include proportional/classical book design presets only with documented formula and clear names"; "large/small
    // formats". PrintMargins.All documents the formula and its source: a ninth of the page inside and at the top, two ninths
    // outside and at the bottom. The text area then keeps the proportions of any page, and facing pages mirror it.
    [ Theory( DisplayName = "The classical ninths leave a page of any size a text area of its own proportions, twice as far from the outside and the bottom as from the inside and the top" ) ]
    [ InlineData( 74_000, 105_000 ) ]
    [ InlineData( 120_000, 180_000 ) ]
    [ InlineData( 210_000, 148_000 ) ]
    [ InlineData( 841_000, 1_189_000 ) ]
    public void KeepsPageProportions( long width, long height )
    {
        var profile = PrintProfileStating( ( "margin", "classical-ninths" ), ( "gutter", 0 ) );
        var ( inside, outside, top, bottom ) = ( width / 9, 2 * width / 9, height / 9, 2 * height / 9 );
        var odd = PrintPreviewGuides.ForPage( profile, 0, width, height ).Text;
        Assert.Equal( new PrintBox( inside, top, width - inside - outside, height - top - bottom ), odd );
        Assert.Equal( odd with
        {
            Left = outside
        }, PrintPreviewGuides.ForPage( profile, 1, width, height ).Text );
        Assert.Equal( ( double ) width / height, ( double ) odd.Width / odd.Height, 0.0001 );
    }

    // #416: "manuscript/academic presets"; "use documented values and identify source". The bound thesis of the source
    // PrintMargins.All names: 1.5 in at the left and 1 in on the other sides, on every page. Parts of a page are no lengths,
    // so taking the margins of a proportional preset without its page is an error rather than a margin of a few micrometers.
    [ Fact( DisplayName = "The bound thesis has the documented margins, and a proportional preset gives no margins without a page" ) ]
    public void HoldsAcademicPreset()
    {
        Assert.Equal( new PrintMarginPreset( "thesis-bound", 25_400, 25_400, 25_400, 38_100, false ), PrintMargins.Find( "thesis-bound" ) );
        var thesis = PrintMargins.Find( "thesis-bound" )!;
        Assert.Same( thesis, thesis.On( PrintA5Width, PrintA5Height ) );
        var ninths = PrintMargins.Find( "classical-ninths" )!;
        Assert.Throws<ArgumentOutOfRangeException>( () => PrintMargins.ForPage( ninths, PrintProfileStating(), true ) );
        Assert.Equal( 0, ninths.On( PrintA5Width, PrintA5Height ).PageParts );
    }

    // #416: "gutter value/position". A gutter along the top is added to the top margin of every page, whichever way the side
    // margins mirror and the pages are bound, and takes nothing from the sides; the default still adds it at the binding edge.
    [ Theory( DisplayName = "A gutter at the top widens the top margin of every page and leaves the sides alone, where one at the binding edge widens the bound side" ) ]
    [ InlineData( "mirrored-book", "left" ) ]
    [ InlineData( "mirrored-book", "right" ) ]
    [ InlineData( "moderate", "left" ) ]
    [ InlineData( "moderate", "right" ) ]
    public void BindsAlongTop( string margin, string binding )
    {
        var preset = PrintMargins.Find( margin )!;
        foreach ( var odd in new[] { true, false } )
        {
            var bare = For( "binding-edge", 0, odd );
            Assert.Equal( bare, For( "top", 0, odd ) );
            Assert.Equal( bare with
            {
                Top = bare.Top + 7_000
            }, For( "top", 7, odd ) );
            var side = For( "binding-edge", 7, odd );
            Assert.Equal( ( bare.Top, bare.Bottom, bare.Left + bare.Right + 7_000 ), ( side.Top, side.Bottom, side.Left + side.Right ) );
        }

        return;

        PrintPageMargins For( string position, int gutter, bool odd ) =>
            PrintMargins.ForPage( preset, PrintProfileStating( ( "gutter", gutter ), ( "gutterPosition", position ), ( "binding", binding ) ), odd );
    }
}
