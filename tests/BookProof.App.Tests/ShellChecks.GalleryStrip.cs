using Avalonia.Headless.XUnit;
using Vipl.BookProof.Ribbon.Rendering;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    // #709, "unclipped localized labels": the cards of a gallery are as wide as the longest name of a style or a book theme in the interface language. V18 shows whole cards
    // only, and pages by them, so the strip takes another width with the cards. 76 DIP is the width of the design, 81 that of Serbian Cyrillic and 125 the widest.
    [ AvaloniaTheory( DisplayName = "The strip of a gallery shows whole cards whatever width a language gives them" ) ]
    [ InlineData( 76, false, 5 ) ]
    [ InlineData( 81, false, 5 ) ]
    [ InlineData( 125, false, 3 ) ]
    [ InlineData( 76, true, 3 ) ]
    [ InlineData( 81, true, 3 ) ]
    [ InlineData( 125, true, 2 ) ]
    public void GalleryStripShowsWholeCards( double cardWidth, bool quick, int shown )
    {
        var cards = StudioControls.Row( [ .. Enumerable.Range( 1, 9 ).Select( _ => new Button
        {
            Width = cardWidth
        } ) ] );
        cards.Spacing = StudioLayout.Number( "StyleGallery.Spacing" );
        var strip = RibbonGallery.Create( cards, "All", _ => new Border(), () =>
        {
        }, quick, cardWidth );
        var window = new Window
        {
            Content = strip
        };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var viewport = strip.GetVisualDescendants().OfType<ScrollViewer>().Single();
        Assert.Equal( shown * cardWidth + ( shown - 1 ) * cards.Spacing, viewport.Bounds.Width );
        window.Close();
    }
}
