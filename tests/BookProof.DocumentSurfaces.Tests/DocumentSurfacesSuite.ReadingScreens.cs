using Avalonia;
using Avalonia.Headless.XUnit;
using Xunit;

namespace Vipl.BookProof.DocumentSurfaces.Tests;

public sealed partial class DocumentSurfacesSuite
{
    // #414: "Default Reading reflows continuous logical text into adjacent screen-height reading columns". A turn to the next screen shows a whole band only when
    // the bands stand one screen apart, so the space between two of them belongs to the columns and not to the caller.
    [ Fact( DisplayName = "Bands of reading columns stand one screen apart, and a block taller than a band makes only its own band longer" ) ]
    public void BandsStandOneScreenApart()
    {
        var columns = TwoColumns();
        double[] heights = [ 60, 60, 60, 160, 50 ];
        Rect[] expected = [ new( 10, 20, 100, 60 ),
            new( 130, 20, 100, 60 ),
            new( 10, 150, 100, 60 ),
            new( 130, 150, 100, 160 ),
            new( 10, 340, 100, 50 ) ];
        Assert.Equal( expected, heights.Select( height => columns.Place( height ) ) );
        Assert.Equal( [ 20, 150, 340 ], columns.Bands );
        Assert.Equal( 440, columns.Bottom );
    }

    // #414: "optionally break the next column/reading segment at source page boundaries, but default markers do not interrupt reflow".
    [ Fact( DisplayName = "A block that opens a column goes to the top of the next one, and leaves no column empty" ) ]
    public void OpensColumns()
    {
        var columns = TwoColumns();
        Rect[] placed = [ columns.Place( 10, true ), columns.Place( 10 ), columns.Place( 10, true ), columns.Place( 10, true ), columns.Place( 10 ) ];
        Point[] expected = [ new( 10, 20 ), new( 10, 40 ), new( 130, 20 ), new( 10, 150 ), new( 10, 170 ) ];
        Assert.Equal( expected, placed.Select( block => block.Position ) );
    }

    // #434: "No source mutation, no clipping; test long paragraphs". A turn by the height of the screen cuts the line at its edge in two halves, and neither
    // screen shows it whole.
    [ Fact( DisplayName = "Turning screens of a continuous text loses no line and leaves none in two halves, and turning back shows the same screens" ) ]
    public void TurnsByWholeLines()
    {
        ReadingScreens screens = new( [ new( 0, 1000 ) ], 250, Lines );
        double[] forth = [ .. Turns( 0, screens.After ) ];
        Assert.Equal( [ 0, 240, 480, 720, 960 ], forth );
        Assert.Equal( forth.Reverse(), Turns( 960, screens.Before ) );

        // The end of the text stands at the bottom of the last screen, so that screen can begin inside a line. The one before it still ends with this line.
        Assert.Equal( 540, screens.Before( 765 ) );
        return;

        static ( double, double )? Lines( double edge ) => edge % 30 is var rest and > 0 ? ( edge - rest, edge - rest + 30 ) : null;
    }

    // #434 and #414. What a reader turns to is a band of columns or a sheet from its top, whatever part of the one before it the screen still shows.
    [ Fact( DisplayName = "Turning shows every band and every sheet from its top, and a band longer than the screen in several turns" ) ]
    public void TurnsToTheTopOfEveryPart()
    {
        ReadingScreens sheets = new( [ new( 0, 400 ), new( 500, 900 ), new( 1000, 1400 ) ], 700, _ => null );
        CheckTurns( sheets, [ 0, 500, 1000 ], [ 1000, 500, 0 ] );

        ReadingScreens bands = new( [ new( 0, 280 ), new( 300, 1000 ), new( 1050, 1330 ) ], 300, _ => null );
        CheckTurns( bands, [ 0, 300, 600, 900, 1050 ], [ 1050, 700, 400, 300, 0 ] );

        // The text of a title sheet ends far above its lower edge. Turning back shows the text and not the empty paper under it.
        ReadingScreens title = new( [ new( 0, 60 ), new( 923, 1800 ) ], 737, _ => null );
        CheckTurns( title, [ 0, 923, 1660 ], [ 1660, 923, 0 ] );
    }

    // #434. A picture that is taller than the screen has no whole line to begin with: the turn goes on through it instead of staying at its top.
    [ Fact( DisplayName = "Turning goes on through a picture that is taller than the screen" ) ]
    public void TurnsThroughATallPicture()
    {
        ReadingScreens screens = new( [ new( 0, 950 ) ], 250, edge => edge is > 100 and < 900 ? ( 100, 900 ) : null );
        CheckTurns( screens, [ 0, 100, 350, 600, 850 ], [ 850, 650, 400, 150, 0 ] );
    }

    // #414 ("direct chapter/section picker", "Exact fragment navigation"). A reader who goes to the beginning of the text or of a sheet sees the margin above it, as after opening the book. Every other
    // place stands at the top itself, and so does the exact place that a reader left.
    [ AvaloniaTheory( DisplayName = "A place that begins the text or a sheet is shown with the margin above it, and every other one from its first line" ) ]
    [ InlineData( DocumentFlow.Continuous ) ]
    [ InlineData( DocumentFlow.Pages ) ]
    public void BeginsWithTheMargin( DocumentFlow flow )
    {
        const int opening = 30;
        EditingSession session = new()
        {
            Workspace =
            {
                Mode = WorkMode.Edit,
                Flow = flow
            }
        };
        var paragraphs = Enumerable.Repeat( $"<p>{LongParagraph}</p>", opening ).ToList();
        using InkPage page = new( string.Concat( [ .. paragraphs, $"<p><span role=\"doc-pagebreak\" id=\"p2\" aria-label=\"2\"></span>{LongParagraph}</p>", .. paragraphs ] ), session );
        Assert.Equal( 0, ShownAt( 7, offBand: false ), 1.0 );
        var margin = ShownAt( 0, offBand: false );
        Assert.True( margin > 1 && page.Scroll.Offset.Y == 0, $"The text begins {margin} below the top of the screen" );
        Assert.Equal( 0, ShownAt( 0, offBand: true ), 1.0 );
        // A sheet begins with the paragraph that carries the mark of a source page.
        Assert.Equal( flow == DocumentFlow.Pages ? 2 : 1, page.Flow.PageCount );
        Assert.Equal( flow == DocumentFlow.Pages ? margin : 0, ShownAt( opening, offBand: false ), 1.0 );
        Assert.Equal( 0, ShownAt( opening + 1, offBand: false ), 1.0 );
        // On a phone that is held sideways the margin would leave no room for the text (#573, criterion 3).
        page.Window.Height = margin;
        page.Settle();
        Assert.Equal( 0, ShownAt( 0, offBand: false ), 1.0 );
        return;

        double ShownAt( int index, bool offBand )
        {
            page.Document.ScrollDesignBlock( page.Scroll, index, 0, offBand );
            page.Settle();
            return page.BoxOf( page.Document.Blocks[ index ] ).Top - page.BoxOf( page.Scroll ).Top;
        }
    }

    // #414 changes how the beginning of a chapter is shown and leaves the comparison as the owner approved it (Baselines/linux/compare-two-way.png, #646, #617): the synchronization aligns the text of the two
    // books, so there the first paragraph stands at the top, whatever the chapter opens with.
    [ AvaloniaFact( DisplayName = "In a comparison the beginning of the text stands at the top of the screen, as the synchronization aligns the two books" ) ]
    public void AComparisonIsAlignedByItsText()
    {
        EditingSession session = new()
        {
            Workspace =
            {
                Mode = WorkMode.Compare
            }
        };
        using InkPage page = new( string.Concat( Enumerable.Repeat( $"<p>{LongParagraph}</p>", 30 ) ), session );
        page.Document.ScrollDesignBlock( page.Scroll, 0, 0, offBand: false );
        page.Settle();
        Assert.Equal( page.BoxOf( page.Scroll ).Top, page.BoxOf( page.Document.Blocks[ 0 ] ).Top, 1.0 );
        Assert.True( page.Scroll.Offset.Y > 1 );
    }

    // #414 ("Reading progress") and #437: a bookmark and the progress name the first line that the screen shows whole. The viewport knows only how much of the paragraph is above the screen.
    [ AvaloniaFact( DisplayName = "The first whole line below a height of a paragraph is named by its text, and there is none below the last line" ) ]
    public void FindsTheFirstWholeLine()
    {
        using InkPage page = new( $"<p>Kant<br/>{LongParagraph}</p>", width: 320 );
        var display = page.Block( 0 );
        var lines = display.TextLayout.TextLines;
        var top = display.Padding.Top;
        // The break is a character on the page and none in the text.
        int?[] offsets = [ .. lines.Select( ( line, index ) => ( int? ) ( index == 0 ? 0 : line.FirstTextSourceIndex - Environment.NewLine.Length ) ), null ];
        Assert.True( lines.Count > 3 && offsets[ 1 ] == "Kant".Length );
        for ( var index = 0; index < lines.Count; index ++ )
        {
            Assert.Equal( offsets[ index ], DesignTextSelection.LineBelow( display, top ) );
            Assert.Equal( offsets[ index + 1 ], DesignTextSelection.LineBelow( display, top + lines[ index ].Height / 2 ) );
            top += lines[ index ].Height;
        }
    }

    /// <summary>The screens that a reader sees from the beginning of a text to its end, and from its last screen back.</summary>
    private static void CheckTurns( ReadingScreens screens, double[] forth, double[] back )
    {
        Assert.Equal( forth, Turns( 0, screens.After ) );
        Assert.Equal( back, Turns( back[ 0 ], screens.Before ) );
    }

    /// <summary>Two columns of 100 with a space of 20, bands of 100 from 20 on with a space of 30, and a space of 10 between two blocks.</summary>
    private static ReadingColumns TwoColumns() => new( 2, new( 10, 20, 220, 100 ), 20, 10, 30, false );

    /// <summary>The screens from an offset on, up to the end of the text in the direction of the turn.</summary>
    private static IEnumerable<double> Turns( double offset, Func<double, double?> turn )
    {
        for ( double? shown = offset; shown is { } screen; shown = turn( screen ) )
        {
            yield return screen;
        }
    }
}
