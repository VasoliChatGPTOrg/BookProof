using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Primitives.PopupPositioning;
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
    public static Control Create( Control cards, string title, Func<Flyout, Control> expand, Action cancelPreview, bool quick = false )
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
        return Row( viewport, new StackPanel
        {
            Children = { previous, next, more }
        } );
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
