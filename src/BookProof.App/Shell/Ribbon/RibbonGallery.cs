using Avalonia.Controls.Primitives;
using Avalonia.Layout;

namespace Vipl.BookProof.App.Shell.Ribbon;

/// <summary>
/// The inline strip and its light-dismiss gallery navigate the same catalog. The strip shows whole cards only: its width is
/// a number of card widths, and paging moves by that many cards. Expansion never invokes an editor.
/// </summary>
internal static class RibbonGallery
{
    internal static Control Create( Control cards, string title, Func<Flyout, Control> expand, Action cancelPreview, bool quick = false )
    {
        var viewport = new ScrollViewer
        {
            Classes = { "studio-style-gallery-viewport" },
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = cards
        };
        viewport.Classes.Set( "studio-quick-gallery", quick );
        // The expanded gallery covers the strip it expands, starting at the strip's top-left corner.
        var menu = new Flyout
        {
            Placement = PlacementMode.AnchorAndGravity,
            PlacementAnchor = Avalonia.Controls.Primitives.PopupPositioning.PopupAnchor.TopLeft,
            PlacementGravity = Avalonia.Controls.Primitives.PopupPositioning.PopupGravity.BottomRight,
            FlyoutPresenterClasses = { "studio-gallery-flyout" }
        };
        var previous = Arrow( UiText.RibbonPreviousGalleryItems, StudioControls.Glyph( "chevron-up" ) );
        previous.Classes.Add( "studio-gallery-page" );
        var next = Arrow( UiText.RibbonNextGalleryItems, StudioControls.Glyph( "chevron-down" ) );
        next.Classes.Add( "studio-gallery-page" );
        var more = Arrow( title, StudioControls.Glyph( "gallery-expand" ) );
        more.Classes.Add( "studio-gallery-more" );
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
        return StudioControls.Row( viewport, new StackPanel
        {
            Classes = { "studio-gallery-navigation" },
            Children = { previous, next, more }
        } );
    }

    private static Button Arrow( string caption, Control glyph )
    {
        var button = new Button
        {
            Content = glyph,
            Classes = { "studio-gallery-arrow", "studio-command" }
        };
        StudioControls.Describe( button, caption );
        return button;
    }
}
