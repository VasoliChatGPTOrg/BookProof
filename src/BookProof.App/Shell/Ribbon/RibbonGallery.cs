using Avalonia.Controls.Primitives;
using Avalonia.Layout;

namespace BookProof.App.Shell.Ribbon;

/// <summary>The inline strip and its light-dismiss gallery navigate the same catalog. Expansion never invokes an editor.</summary>
internal static class RibbonGallery
{
    internal static Control Create( Control cards, string title, Func<Flyout, Control> expand, Action cancelPreview )
    {
        var viewport = new ScrollViewer
        {
            Classes = { "studio-style-gallery-viewport" },
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = cards
        };
        var menu = new Flyout
        {
            Placement = PlacementMode.BottomEdgeAlignedLeft
        };
        menu.Opening += ( _, _ ) => menu.Content = expand( menu );
        menu.Closed += ( _, _ ) =>
        {
            cancelPreview();
            menu.Content = null;
        };
        var previous = Arrow( UiText.RibbonPreviousGalleryItems, "chevron-down" );
        previous.Classes.Add( "studio-gallery-previous" );
        var next = Arrow( UiText.RibbonNextGalleryItems, "chevron-down" );
        var more = Arrow( title, "chevron-down" );
        more.Flyout = menu;
        previous.Click += ( _, _ ) => viewport.Offset = new( Math.Max( 0, viewport.Offset.X - viewport.Viewport.Width ), 0 );
        next.Click += ( _, _ ) => viewport.Offset = new( Math.Min( Math.Max( 0, viewport.Extent.Width - viewport.Viewport.Width ), viewport.Offset.X + viewport.Viewport.Width ), 0 );
        return StudioControls.Row( viewport, new StackPanel
        {
            Children = { previous, next, more }
        } );
    }

    private static Button Arrow( string caption, string icon )
    {
        var button = new Button
        {
            Content = StudioControls.Glyph( icon ),
            Classes = { "studio-gallery-arrow", "studio-command" }
        };
        StudioControls.Describe( button, caption );
        return button;
    }
}
