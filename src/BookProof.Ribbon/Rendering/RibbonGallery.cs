using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Primitives.PopupPositioning;
using Vipl.BookProof.UI.Controls;
using Vipl.BookProof.UI.Localization;
using Vipl.BookProof.UI.Themes;
using static Vipl.BookProof.UI.Controls.StudioControls;

namespace Vipl.BookProof.Ribbon.Rendering;

/// <summary>
/// The inline strip and its light-dismiss gallery navigate the same catalog. The strip shows whole cards only: its width is
/// a number of card widths, and paging moves by that many cards. Expansion never invokes an editor.
/// </summary>
public static class RibbonGallery
{
    private static readonly string[] StripWidths = [ "StyleGallery.Viewport.Width", "StyleGallery.Quick.Width", "StyleGallery.Compact.Width" ];

    /// <param name="cards">The cards of the strip in one row.</param>
    /// <param name="title">The name of the command that expands the gallery.</param>
    /// <param name="expand">Builds the expanded gallery each time it opens.</param>
    /// <param name="cancelPreview">Takes back what hovering a card shows in the document.</param>
    /// <param name="quick">Whether the strip is the short one of Home.</param>
    /// <param name="cardWidth">The width of one card, when it differs from the one the widths of the strip are made for.</param>
    public static Control Create( Control cards, string title, Func<Flyout, Control> expand, Action cancelPreview, bool quick = false, double? cardWidth = null )
    {
        var viewport = new ScrollViewer
        {
            Classes = { StudioClasses.StyleGalleryViewport },
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = cards
        };
        viewport.Classes.Set( StudioClasses.QuickGallery, quick );
        // The expanded gallery covers the strip it expands, starting at the strip's top-left corner.
        var menu = new Flyout
        {
            Placement = PlacementMode.AnchorAndGravity,
            PlacementAnchor = PopupAnchor.TopLeft,
            PlacementGravity = PopupGravity.BottomRight,
            FlyoutPresenterClasses = { StudioClasses.GalleryFlyout }
        };
        var previous = Arrow( ControlsText.RibbonPreviousGalleryItems, Glyph( "chevron-up" ) );
        previous.Classes.Add( StudioClasses.GalleryPage );
        var next = Arrow( ControlsText.RibbonNextGalleryItems, Glyph( "chevron-down" ) );
        next.Classes.Add( StudioClasses.GalleryPage );
        var more = Arrow( title, Glyph( "gallery-expand" ) );
        more.Tag = menu;
        more.Click += ( _, _ ) => menu.ShowAt( viewport );
        menu.Opening += ( _, _ ) => menu.Content = expand( menu );
        menu.Closed += ( _, _ ) =>
        {
            cancelPreview();
            menu.Content = null;
        };
        previous.Click += ( _, _ ) => viewport.Offset = new( Math.Max( 0, viewport.Offset.X - viewport.Viewport.Width ), 0 );
        next.Click += ( _, _ ) => viewport.Offset = new( Math.Min( Math.Max( 0, viewport.Extent.Width - viewport.Viewport.Width ), viewport.Offset.X + viewport.Viewport.Width ), 0 );
        var strip = Row( viewport, new StackPanel
        {
            Children = { previous, next, more }
        } );
        if ( cardWidth is { } width )
        {
            FitWholeCards( strip, width );
        }
        return strip;
    }

    /// <summary>Gives the strip, in each of its widths, the number of whole cards that comes closest to it.</summary>
    private static void FitWholeCards( Control strip, double cardWidth )
    {
        var gap = StudioLayout.Number( "StyleGallery.Spacing" );
        foreach ( var metric in StripWidths )
        {
            var cards = Math.Max( 1, Math.Round( ( StudioLayout.Number( metric ) + gap ) / ( cardWidth + gap ) ) );
            StudioLayout.Replace( strip, metric, cards * ( cardWidth + gap ) - gap );
        }
    }

    private static Button Arrow( string caption, Control glyph )
    {
        var button = new Button
        {
            Content = glyph,
            Classes = { StudioClasses.GalleryArrow, StudioClasses.Command }
        };
        Describe( button, caption );
        return button;
    }
}
