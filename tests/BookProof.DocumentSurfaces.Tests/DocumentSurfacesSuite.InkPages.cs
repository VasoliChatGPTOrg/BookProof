using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Vipl.BookProof.Core;
using Vipl.BookProof.DocumentSurfaces.Localization;
using Xunit;
using static Vipl.BookProof.View.TestFixtures.FingerGestures;
using InkMode = Vipl.BookProof.DocumentSurfaces.DesignInkController.InkMode;

namespace Vipl.BookProof.DocumentSurfaces.Tests;

public sealed partial class DocumentSurfacesSuite
{
    private const string LongParagraph = "Kant writes about the beautiful before he comes to the sublime, which no form can hold and which moves the mind all the more for it.";
    private const string TwoParagraphs = $"<p>{LongParagraph}</p><p>The second paragraph follows.</p>";

    // #439 ("Store ink relative to semantic block/range and normalized local coordinates; handle reflow"; "zoom/rotation"): turning a tablet makes the page
    // narrower, and a zoom builds it anew with larger text.
    [ AvaloniaFact( DisplayName = "A line drawn under words stays under them when the page becomes narrower and when its text becomes larger" ) ]
    public void InkStaysWithItsWords()
    {
        const string words = "the sublime";
        using InkPage page = new( TwoParagraphs );
        page.Take( InkMode.Pen );
        var place = page.BoxOf( words );
        page.Drag( place.BottomLeft, place.BottomRight );
        Assert.True( IsUnder( page ) );
        page.Window.Width = 420;
        Assert.True( IsUnder( page ) && page.BoxOf( words ).Top > place.Top, "The words did not move to another line" );
        using InkPage larger = new( TwoParagraphs, page.Session, zoom: 2 );
        Assert.True( IsUnder( larger ) && larger.BoxOf( words ).Width > 1.9 * place.Width, "The words did not become larger" );
        return;

        static bool IsUnder( InkPage page )
        {
            var ink = Assert.Single( page.Ink() );
            var place = page.BoxOf( words );
            return Point.Distance( ink.TopLeft, place.BottomLeft ) < 1 && Point.Distance( ink.BottomRight, place.BottomRight ) < 1;
        }
    }

    // #439 ("margin ink and over-text"; "Ink in the margin between blocks or outside a block's box").
    [ AvaloniaFact( DisplayName = "Ink in a margin or between two paragraphs keeps its height beside its words and never leaves the page" ) ]
    public void InkStandsInMargins()
    {
        using InkPage page = new( TwoParagraphs );
        page.Take( InkMode.Marker );
        var ( first, second ) = ( page.BoxOf( page.Block( 0 ) ), page.BoxOf( page.Block( 1 ) ) );
        page.Drag( new( first.Left - 12, first.Top + 4 ), new( first.Left - 12, first.Bottom - 4 ) );
        page.Drag( new( second.Right + 6, second.Top ), new( second.Right + 18, second.Bottom ) );
        page.Drag( new( second.Left + 40, second.Top - 3 ), new( second.Left + 90, second.Top - 3 ) );
        Assert.Equal( [ 0, 1, 1 ], page.Session.Workspace.Ink.Select( stroke => stroke.Excerpt.Contains( "second", StringComparison.Ordinal ) ? 1 : 0 ) );
        page.Window.Width = 420;
        page.Settle();
        ( first, second ) = ( page.BoxOf( page.Block( 0 ) ), page.BoxOf( page.Block( 1 ) ) );
        Assert.True( page.Ink() is [ var left, var right, var between ]
            && Near( left.Left, first.Left - 12 ) && left.Top > first.Top && left.Bottom < first.Bottom
            && Near( right.Left, second.Right + 6 ) && Near( right.Top, second.Top )
            && Near( between.Left, second.Left + 40 ) && Near( between.Top, second.Top - 3 ),
            "Ink in a margin left its place beside the text" );
        page.Drag( new( first.Left - 20, first.Top + 4 ), new( 2, first.Top + 4 ) );
        using InkPage narrow = new( $"<div style='margin: 0'>{TwoParagraphs}</div>", page.Session, 300 );
        Assert.All( narrow.Ink(), ink => Assert.True( ink.Left >= 0 && ink.Right <= narrow.Window.Width, "Ink left the page" ) );
        return;

        static bool Near( double place, double expected ) => Math.Abs( place - expected ) < 1;
    }

    // #439 ("handle ... changed anchors, orphaned strokes explicitly"; "no document edits"). Ink used to take its text from the offsets of the source that was
    // opened, so a stroke drawn after typing earlier in the chapter belonged to a piece of two paragraphs.
    [ AvaloniaFact( DisplayName = "Ink drawn after typing belongs to the paragraph under it, and ink on a paragraph that was changed is kept but not shown" ) ]
    public void InkFollowsTyping()
    {
        using InkPage page = new( TwoParagraphs );
        page.Take( InkMode.Pen );
        Underline( "about" );
        Underline( "second" );
        page.Type( 0, "Now " + LongParagraph );
        var draft = page.Buffer.Draft;
        Assert.True( page.Ink() is [ var second ] && Point.Distance( second.TopLeft, page.BoxOf( "second" ).BottomLeft ) < 1, "The ink did not stay with its paragraph" );
        Underline( "follows" );
        Assert.Equal( "<p>The second paragraph follows.</p>", page.Session.Workspace.Ink[ ^ 1 ].Excerpt );
        page.Type( 0, LongParagraph );
        Assert.Equal( 3, page.Ink().Length );
        Assert.True( page.Buffer.Draft != draft && page.Buffer.Draft == page.Buffer.Baseline, "Drawing changed the text" );
        return;

        void Underline( string word )
        {
            var place = page.BoxOf( word );
            page.Drag( place.BottomLeft, place.BottomRight );
        }
    }

    // #439 ("ink on images"): a picture between two paragraphs takes ink as well, relative to its own box.
    [ AvaloniaFact( DisplayName = "Ink on a picture belongs to the picture" ) ]
    public void InkStandsOnPictures()
    {
        const string picture = "<img src=\"a.png\" alt=\"A picture that cannot be loaded shows this text\"/>";
        using InkPage page = new( $"<p>First.</p>{picture}<p>Last.</p>" );
        page.Take( InkMode.Pen );
        var host = Assert.Single( page.Document.Pictures ).Value;
        var place = page.BoxOf( host );
        page.Drag( place.TopLeft + new Point( 5, 5 ), place.Center );
        Assert.True( page.Session.Workspace.Ink is [ { Excerpt: picture, Place: null } ], "The ink did not take the picture" );
        page.Window.Width = 420;
        page.Settle();
        Assert.True( Point.Distance( Assert.Single( page.Ink() ).BottomRight, page.BoxOf( host ).Center ) < 1, "The ink left the picture" );
    }

    // #439 ("undo/erase by stroke", "eraser hit testing", "selection-mode separation").
    [ AvaloniaFact( DisplayName = "An eraser that is dragged takes every stroke on its way, each as one Undo step, and a click takes only the last one" ) ]
    public async Task ErasesOnItsWay()
    {
        EditingSession session = new();
        session.SetBook( Side, await ChapterBook( ( InkPage.Path, TwoParagraphs ) ) );
        using InkPage page = new( TwoParagraphs, session );
        page.Block( 0 ).Background = Brushes.Transparent; // Headless text is hit only on a background.
        page.Take( InkMode.Pen );
        var place = page.BoxOf( page.Block( 0 ) );
        foreach ( var x in new[] { 40, 80, 120, 200 } )
        {
            page.Drag( new( place.Left + x, place.Top ), new( place.Left + x, place.Bottom ) );
        }

        page.Drag( new( place.Left + 190, place.Center.Y ), new( place.Left + 210, place.Center.Y ) );
        var history = page.Session.HistoryCount;
        page.Take( InkMode.Eraser );
        page.Drag( new Point( place.Left + 200, place.Center.Y ) );
        Assert.True( page.Ink().Length == 4 && page.Session.HistoryCount == history + 1, "A click did not take only the stroke drawn last" );
        page.Drag( new( place.Left + 30, place.Center.Y ), new( place.Left + 130, place.Center.Y ) );
        Assert.True( Assert.Single( page.Ink() ).Left > place.Left + 190 && page.Session.HistoryCount == history + 4, "The eraser did not take the strokes on its way one by one" );
        page.Drag( new( place.Left + 30, place.Center.Y ), new( place.Left + 130, place.Center.Y ) );
        Assert.Equal( DocumentSurfacesText.InkNothingToErase, page.Reports[ ^ 1 ] );
        await page.Session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.Equal( 2, page.Ink().Length );
        Assert.True( page.Block( 0 ).SelectedText.Length == 0, "Drawing selected text" );
        await page.Tools.ToggleInkMode( InkMode.Eraser );
        page.Settle();
        page.Drag( place.TopLeft + new Point( 1, 5 ), place.TopLeft + new Point( 200, 5 ) );
        Assert.True( page.Block( 0 ).SelectedText.Length > 0 && page.Ink().Length == 2, "Without a tool the pointer did not select text again" );
    }

    // #439 ("Native mouse/touch/stylus strokes"; "Test draw vs scroll").
    [ AvaloniaFact( DisplayName = "One finger draws, and two fingers move or zoom the page and leave no ink" ) ]
    public void DrawsWithOneFinger()
    {
        using InkPage page = new( string.Concat( Enumerable.Repeat( TwoParagraphs, 12 ) ) );
        List<double> zooms = [];
        var ended = 0;
        page.Scroll.AddHandler( InputElement.PinchEvent, ( _, e ) => zooms.Add( e.Scale ) );
        page.Scroll.AddHandler( InputElement.PinchEndedEvent, ( _, _ ) => ended ++ );
        page.Take( InkMode.Pen );
        Slide( page.Window, new( 120, 300 ), new( 60, - 150 ) );
        Assert.True( page.Ink() is [ { Width: > 59 and < 61, Height: > 149 and < 151 } ] && page.Scroll.Offset == default, "A finger did not draw where it went" );

        SlideBoth( page.Window, ( new( 200, 300 ), new( 0, - 150 ) ), ( new( 300, 300 ), new( 0, - 150 ) ) );
        Assert.True( Math.Abs( page.Scroll.Offset.Y - 150 ) < 1 && zooms.Count == 0, "Two fingers did not move the page with them" );
        SlideBoth( page.Window, ( new( 200, 300 ), new( - 100, 0 ) ), ( new( 300, 300 ), new( 100, 0 ) ) );
        Assert.True( zooms.Count > 0 && Math.Abs( zooms[ ^ 1 ] - 3 ) < .01 && ended == 1 && Math.Abs( page.Scroll.Offset.Y - 150 ) < 1, "Two fingers did not zoom the page" );
        Assert.Single( page.Session.Workspace.Ink );

        page.Take( InkMode.Eraser );
        page.Scroll.Offset = default;
        page.Settle();
        Tap( page.Window, page.Ink()[ 0 ].Center );
        Assert.Empty( page.Session.Workspace.Ink );
    }

    // #439 ("stylus strokes including pressure where supported"; "palm rejection"). A swipe leaves the page gliding, and the pen must find it still.
    [ AvaloniaFact( DisplayName = "A pen draws with its pressure and erases with its other end, and once it is in use a hand on the page leaves no ink" ) ]
    public void DrawsWithPen()
    {
        using InkPage page = new( string.Concat( Enumerable.Repeat( TwoParagraphs, 12 ) ) );
        page.Take( InkMode.Pencil );
        page.DrawWithPen( RawInputModifiers.None, ( new( 120, 100 ), .2f ), ( new( 160, 100 ), .6f ), ( new( 200, 100 ), 1 ) );
        Assert.Equal( [ .2, .6, 1 ], Assert.Single( page.Session.Workspace.Ink ).Points.Select( point => Math.Round( point.Pressure, 3 ) ) );
        Slide( page.Window, new( 120, 300 ), new( 60, - 150 ), FastMoves );
        Assert.True( page.Session.Workspace.Ink.Length == 1 && page.Scroll.Offset.Y > 0, "A finger drew beside the pen instead of moving the page" );
        page.DrawWithPen( RawInputModifiers.None, ( new( 120, 200 ), 1 ), ( new( 160, 200 ), 1 ), ( new( 200, 200 ), 1 ) );
        Assert.Equal( new Rect( 120, 200, 80, 0 ), Rounded( page.Ink()[ ^ 1 ] ) );
        page.DrawWithPen( RawInputModifiers.PenEraser, ( new( 160, 200 ), 1 ) );
        Assert.Single( page.Session.Workspace.Ink );
        _ = page.Tools.ToggleInkMode( InkMode.Pencil );
        page.Take( InkMode.Pencil );
        Slide( page.Window, new( 120, 300 ), new( 60, - 150 ) );
        Assert.Equal( 2, page.Session.Workspace.Ink.Length );
        return;

        static Rect Rounded( Rect box ) => new( Math.Round( box.X ), Math.Round( box.Y ), Math.Round( box.Width ), Math.Round( box.Height ) );
    }

    // #439 ("brush presets/custom color/width"): a tool draws with its brush of the moment, and later choices leave earlier strokes alone.
    [ AvaloniaFact( DisplayName = "Every tool draws with its own brush, and choosing another one leaves the drawn strokes as they are" ) ]
    public void DrawsWithBrushes()
    {
        using InkPage page = new( TwoParagraphs );
        page.Take( InkMode.Pen );
        page.Drag( new( 120, 100 ), new( 200, 100 ) );
        page.Brushes = page.Brushes.With( InkTool.Pen, new( "#8DCBAA", 6 ) );
        page.Drag( new( 120, 120 ), new( 200, 120 ) );
        page.Take( InkMode.Marker );
        page.Drag( new( 120, 140 ), new( 200, 140 ) );
        var first = new InkBrushes();
        Assert.Equal( [ ( InkTool.Pen, first.Pen ), ( InkTool.Pen, new( "#8DCBAA", 6 ) ), ( InkTool.Marker, first.Marker ) ],
            page.Session.Workspace.Ink.Select( stroke => ( stroke.Tool, new InkBrush( stroke.Color, stroke.Width ) ) ) );
        Assert.Equal( 3, page.Flow.InkLayer.StrokesDrawn );
    }
}
