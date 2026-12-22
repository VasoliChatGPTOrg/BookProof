using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Vipl.BookProof.UI.Controls;

/// <summary>
/// Keeps the menu of a list or a tree with the row it was opened on (#573). Such a menu acts on the selected rows. A right click selects the row it presses, but a
/// finger selects only when it is lifted, after its hold has opened the menu. A held row is therefore selected before the menu opens, as a right click selects it:
/// alone, unless it belongs to the selected rows already.
/// </summary>
public static class RowMenus
{
    /// <summary>Applies to every list and tree of the application that has a menu. The application calls this once when it starts.</summary>
    public static void FollowHeldRows()
    {
        InputElement.ContextRequestedEvent.AddClassHandler<ListBox>( ( list, args ) =>
        {
            if ( UnselectedRow<ListBoxItem>( list, args ) is { } row && list.IndexFromContainer( row ) is >= 0 and var index )
            {
                list.SelectedIndex = index;
            }
        } );
        InputElement.ContextRequestedEvent.AddClassHandler<TreeView>( ( tree, args ) =>
        {
            if ( UnselectedRow<TreeViewItem>( tree, args ) is { } row )
            {
                tree.SelectedItem = tree.TreeItemFromContainer( row );
            }
        } );
    }

    /// <summary>The row a request for the menu of <paramref name="owner"/> came from, when it is not selected yet.</summary>
    private static T? UnselectedRow<T>( Control owner, RoutedEventArgs args ) where T : Control, ISelectable =>
        owner.ContextMenu is not null && ( args.Source as Visual )?.FindAncestorOfType<T>( includeSelf: true ) is { IsSelected: false } row ? row : null;
}
