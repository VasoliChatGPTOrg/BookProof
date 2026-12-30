using Avalonia.Automation;
using Vipl.BookProof.App;
using Vipl.BookProof.UI.Controls;

namespace Vipl.BookProof.SingleView.Tests;

internal sealed partial class SingleViewSuite
{
    /// <summary>Opens each menu and each field with choices of the ribbon pages, the views and the panes once, and looks for an item that a finger cannot press or a person cannot read.</summary>
    internal void MenuReach( int width, int height )
    {
        TouchTest( width,
            height,
            true,
            ( view, _, studio ) =>
    {
        var menus = new HashSet<object>();
        var faults = new List<string>();
        foreach ( var ( workspace, page ) in WorkspacePages( view, studio ) )
        {
            OpenMenus( $"{workspace}/{page.Tag}" );
        }

        foreach ( var mode in new[] { "mode-edit", "mode-compare", "view-code" } )
        {
            Complete( view, studio, mode );
            OpenMenus( mode );
        }

        Complete( view, studio, "layout-reset" );
        foreach ( var pane in studio.ToolDock!.PaneIds.ToArray() )
        {
            ShowPane( view, studio, pane );
            OpenMenus( pane );
        }

        Assert.True( faults.Count == 0, $"{faults.Count} faults: " + string.Join( "; ", faults ) );
        Assert.True( menus.Count > studio.Ribbon.Items.Count, $"Only {menus.Count} menus were opened" );
        return;

        void OpenMenus( string place )
        {
            // The menus of one owner can end another, for example with the pane that holds it.
            Control[] owners = [ .. view.GetVisualDescendants().OfType<Control>() ];
            foreach ( var owner in owners.Where( owner => owner.IsAttachedToVisualTree() && owner is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true, Bounds.Height: > 0 } ) )
            {
                if ( owner is Button { Flyout: MenuFlyout flyout } && menus.Add( flyout ) )
                {
                    flyout.ShowAt( owner );
                    Settle( view );
                    AddFaults( flyout.Items );
                    flyout.Hide();
                    Settle( view );
                }

                if ( owner.ContextMenu is { } menu && menus.Add( menu ) )
                {
                    menu.Open( owner );
                    Settle( view );
                    AddFaults( menu.IsOpen ? menu.Items : [] );
                    menu.Close();
                    Settle( view );
                }

                if ( owner is ComboBox box && menus.Add( box ) )
                {
                    box.IsDropDownOpen = true;
                    Settle( view );
                    AddFaults( Enumerable.Range( 0, box.ItemCount ).Select( box.ContainerFromIndex ) );
                    box.IsDropDownOpen = false;
                    Settle( view );
                }

                continue;

                void AddFaults( IEnumerable<object?> items ) =>
                    faults.AddRange( MenuFaults( view, studio, items ).Select( fault => $"{place}: {AutomationProperties.GetName( owner ) ?? owner.GetType().Name} {fault}" ) );
            }
        }
    } );
    }

    private static IEnumerable<string> MenuFaults( Avalonia.Controls.Window view, StudioWindow studio, IEnumerable<object?> items )
    {
        var target = StudioLayout.Number( "Target.Minimum", studio );
        foreach ( var item in items.OfType<Control>().Where( item => item is MenuItem { IsVisible: true } or ComboBoxItem ).ToArray() )
        {
            var header = ( item as MenuItem )?.Header ?? ( item as ComboBoxItem )?.Content;
            var name = header is TextBlock caption ? caption.Text : header;
            item.BringIntoView();
            Settle( view );
            if ( item.TransformToVisual( view ) is not { } place || new Rect( item.Bounds.Size ).TransformToAABB( place ) is not { Height: > 0 } bounds )
            {
                yield return $"does not show {name}";
                continue;
            }
            var room = item.GetVisualAncestors().OfType<ScrollViewer>().Aggregate( new Rect( view.ClientSize ),
                ( shown, scroll ) => shown.Intersect( new Rect( scroll.Bounds.Size ).TransformToAABB( scroll.TransformToVisual( view )!.Value ) ) );
            if ( !room.Inflate( TargetTolerance ).Contains( bounds ) )
            {
                yield return $"shows {name} at {bounds} beyond its {room}";
            }
            // A phone on its side scales the whole workspace, so the height counts in the units of the layout, as in CheckTouchLayout.
            if ( item.Bounds.Height < target - TargetTolerance )
            {
                yield return $"shows {name} {item.Bounds.Height} high";
            }
            foreach ( var text in item.GetVisualDescendants().OfType<TextBlock>().Where( text => text is { IsEffectivelyVisible: true, Bounds.Width: > 0 } ) )
            {
                if ( text.TextLayout.WidthIncludingTrailingWhitespace > text.Bounds.Width + TargetTolerance || text.TextLayout.TextLines.Any( line => line.HasCollapsed ) )
                {
                    yield return $"cuts {text.Text}";
                }
            }
            if ( item is not MenuItem { Items.Count: > 0, IsEffectivelyEnabled: true } branch )
                continue;
            branch.IsSubMenuOpen = true;
            Settle( view );
            foreach ( var fault in MenuFaults( view, studio, branch.Items ) )
            {
                yield return $"{name} {fault}";
            }
            branch.IsSubMenuOpen = false;
            Settle( view );
        }
    }
}
