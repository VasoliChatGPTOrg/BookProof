using Avalonia.Controls.Primitives;
using Vipl.BookProof.App;
using Vipl.BookProof.Core;
using Vipl.BookProof.DocumentSurfaces;
using static Vipl.BookProof.View.TestFixtures.FingerGestures;

namespace Vipl.BookProof.SingleView.Tests;

// #439. The page takes the ink of one finger while a tool is on, and two fingers still move and zoom it.
internal sealed partial class SingleViewSuite
{
    internal void InkByTouch( string name, int width, int height )
    {
        TouchTest( width,
            height,
            true,
            ( view, _, studio ) =>
    {
        const string words = "editorial";
        Await( studio.ExecuteAsync( "workspace-reading" ) );
        Await( studio.ExecuteAsync( "reading-clean" ) );
        Settle( view );
        CheckReport( view );
        CheckTargets( Bar() );
        Press( "ink-pen" );
        Assert.True( Page().TakesInk, "A tap on the pen of the clean screen did not turn it on" );

        // A swipe with one finger draws where it would scroll without a tool.
        var before = Scroll().Offset;
        Slide( view, Middle() + new Point( - 40, 30 ), new( 80, - 60 ) );
        Assert.True( studio.State.Ink is [ { Tool: InkTool.Pen } ] && Scroll().Offset == before, "One finger did not only draw" );
        var word = PointIn( view, Text(), words );
        Slide( view, word + new Point( - 20, 0 ), new( 40, 0 ) );
        CheckWord();

        // Two fingers move the page together and zoom it apart, and neither leaves ink. The layout of the page follows the zoom.
        var room = Math.Min( 60, Scroll().Extent.Height - Scroll().Viewport.Height );
        SlideBoth( view, ( Middle() + new Point( - 30, 20 ), new( 0, - 60 ) ), ( Middle() + new Point( 30, 20 ), new( 0, - 60 ) ) );
        Assert.True( room > 10 && Scroll().Offset.Y > before.Y + 10 && studio.State.Ink.Length == 2, $"Two fingers moved the page from {before} to {Scroll().Offset} and left {studio.State.Ink.Length} strokes" );
        var zoom = studio.ZoomSlider.Value;
        SlideBoth( view, ( Middle() + new Point( - 20, 0 ), new( - 20, 0 ) ), ( Middle() + new Point( 20, 0 ), new( 20, 0 ) ) );
        WaitForActiveZoom( view, studio );
        Assert.True( studio.ZoomSlider.Value > zoom * 1.5 && studio.State.Ink.Length == 2, $"Two fingers zoomed from {zoom} to {studio.ZoomSlider.Value} % and left {studio.State.Ink.Length} strokes" );
        CheckWord();
        Await( studio.ExecuteAsync( "zoom-reset" ) );

        // The device turns.
        ( view.Width, view.Height ) = ( height, width );
        Settle( view );
        CheckWord();
        CheckReport( view );
        report?.Add( view, "single-view-" + name + "-turned-ink", "single-view", "light" );
        ( view.Width, view.Height ) = ( width, height );
        Settle( view );
        CheckWord();
        report?.Add( view, "single-view-" + name + "-ink", "single-view", "light" );

        // The eraser has the reach of a fingertip, and the bar takes the change back.
        Press( "ink-eraser" );
        Tap( view, PointIn( view, Text(), words ) + new Point( 0, 12 ) );
        Assert.True( studio.State.Ink.Length == 1, "The eraser under a finger left " + studio.State.Ink.Length + " strokes" );
        Press( "undo" );
        Assert.True( studio.State.Ink.Length == 2, "Undo on the clean screen did not bring the stroke back" );
        return;

        Border Bar() => studio.GetVisualDescendants().OfType<Border>().Single( border => border.Classes.Contains( StudioClasses.CleanReadingBar ) );

        ScrollViewer Scroll() => studio.Views[ BookSide.Revision ].DesignScroll!;

        InkLayer Page() => studio.Views[ BookSide.Revision ].DesignFlow!.InkLayer;

        Point Middle() => OnScreen( Scroll() ).Center;

        // A paragraph that was opened for typing would show its text box instead.
        DesignTextBlock Text()
        {
            var text = Scroll().GetVisualDescendants().OfType<DesignTextBlock>().First( block => Shown( block ).StartsWith( "A small editorial test", StringComparison.Ordinal ) );
            text.BringIntoView();
            Settle( view );
            Assert.True( text.IsEffectivelyVisible, "A paragraph was opened for typing while a tool was on" );
            return text;
        }

        void CheckWord()
        {
            var at = PointIn( view, Text(), words );
            var ( stroke, frame, _ ) = Page().Drawn().Single( drawn => drawn.Stroke.Id == studio.State.Ink[ 1 ].Id );
            var middle = Page().TranslatePoint( new( frame.X + stroke.Points.Average( point => point.X ) * frame.Width, frame.Y + stroke.Points[ 0 ].Y * frame.Height ), view )!.Value;
            Assert.True( Point.Distance( at, middle ) < 3, $"The ink stands at {middle} and its word at {at}" );
        }

        void Press( string id )
        {
            var tools = studio.Commands[ id ].OfType<Button>().Where( button => Bar().IsVisualAncestorOf( button ) ).ToArray();
            Assert.True( tools is [ { IsEffectivelyVisible: true } ], $"{id}: {tools.Length} of {studio.Commands[ id ].Count}, " + string.Join( " > ", tools.SelectMany( tool => tool.GetSelfAndVisualAncestors() ).Select( visual => visual.GetType().Name + ":" + visual.IsVisible ) ) );
            var tool = tools[ 0 ];
            Tap( view, OnScreen( tool ).Center );
            Await( studio.WhenIdleAsync() );
            Settle( view );
        }
    } );
    }
}
