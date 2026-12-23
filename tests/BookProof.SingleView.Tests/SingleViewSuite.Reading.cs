using Vipl.BookProof.App;
using Vipl.BookProof.Core;
using Vipl.BookProof.DocumentSurfaces;
using Vipl.BookProof.Reading;
using Vipl.BookProof.View.TestFixtures;

namespace Vipl.BookProof.SingleView.Tests;

// #434 ("Clean mode hides chrome", "no clipping", "tablet/phone", "keyboard/touch") and #414 ("transient toolbar with pen/note/navigation and clear exit").
internal sealed partial class SingleViewSuite
{
    internal void ScreensByTouch( int width, int height )
    {
        TouchTest( width,
            height,
            true,
            ( view, _, studio ) =>
    {
        Await( studio.ExecuteAsync( "workspace-reading" ) );
        Await( studio.ExecuteAsync( "reading-clean" ) );
        Settle( view );
        var scroll = studio.Views[ BookSide.Revision ].DesignScroll!;
        var page = ( Visual ) scroll.Content!;
        var lines = scroll.GetVisualDescendants().OfType<DesignTextBlock>().Where( text => text.IsEffectivelyVisible ).SelectMany( text => TextLines.Of( text, page ) ).ToArray();
        HashSet<( double Top, double Bottom )> read = [ .. Whole() ];
        List<double> screens = [ scroll.Offset.Y ];
        do
        {
            PressOnBar( view, studio, ReadingNavigationCommands.ScreenForward );
            screens.Add( scroll.Offset.Y );
            read.UnionWith( Whole() );
        }
        while ( screens[ ^ 1 ] > screens[ ^ 2 ] );
        Assert.True( screens.Count > 2 && lines.Length > 0 && read.Count == lines.Length,
            $"The screens at {string.Join( ", ", screens )} showed {read.Count} of {lines.Length} lines whole" );

        foreach ( var screen in screens.AsEnumerable().Reverse().Skip( 2 ) )
        {
            PressOnBar( view, studio, ReadingNavigationCommands.ScreenBack );
            Assert.True( scroll.Offset.Y <= screen + 1, $"Going back from the end stopped at {scroll.Offset.Y} instead of {screen}" );
        }

        Assert.Equal( 0, scroll.Offset.Y );
        return;

        IEnumerable<( double Top, double Bottom )> Whole() => lines.Where( line => line.Top >= scroll.Offset.Y - 1 && line.Bottom <= scroll.Offset.Y + scroll.Viewport.Height + 1 );
    } );
    }

    private static Border CleanReadingBarOf( StudioWindow studio ) => studio.GetVisualDescendants().OfType<Border>().Single( border => border.Classes.Contains( StudioClasses.CleanReadingBar ) );

    private static void PressOnBar( Avalonia.Controls.Window view, StudioWindow studio, string id )
    {
        var tool = studio.Commands[ id ].OfType<Button>().Single( CleanReadingBarOf( studio ).IsVisualAncestorOf );
        Assert.True( tool.IsEffectivelyVisible, $"The bar does not show {id}" );
        FingerGestures.Tap( view, OnScreen( tool ).Center );
        Await( studio.WhenIdleAsync() );
        Settle( view );
    }
}
