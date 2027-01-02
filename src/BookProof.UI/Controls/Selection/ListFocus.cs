using Avalonia.Input;
using Avalonia.VisualTree;

namespace Vipl.BookProof.UI.Controls;

/// <summary>
/// Keeps the keyboard in a list while its rows are replaced. The focus leaves the window together with the row that had it, and the next Tab would
/// start again at the beginning of the window. Once the new rows are chosen from, the keyboard goes on from the chosen row, from the one that
/// stands at the same place, or from the controls beside a list that is empty now (#763).
/// </summary>
public readonly ref struct ListFocus
{
    private readonly ListBox _list;
    private readonly NavigationMethod? _reached;
    private readonly int _row;

    public ListFocus( ListBox list )
    {
        ArgumentNullException.ThrowIfNull( list );
        _list = list;
        _reached = FocusInside( list );
        _row = _reached is not null && ( FocusedIn( list ) as Visual )?.FindAncestorOfType<ListBoxItem>( includeSelf: true ) is { } row ? list.IndexFromContainer( row ) : 0;
    }

    public void Dispose()
    {
        if ( _reached is not { } reached || _list.IsKeyboardFocusWithin )
            return;
        // The arrow keys choose the row that they reach. Giving the focus back must not choose one.
        var method = reached == NavigationMethod.Unspecified ? reached : NavigationMethod.Tab;
        if ( _list.ItemCount > 0 )
        {
            var row = _list.SelectedIndex >= 0 ? _list.SelectedIndex : Math.Clamp( _row, 0, _list.ItemCount - 1 );
            _list.ScrollIntoView( row );
            _list.UpdateLayout();
            if ( _list.ContainerFromIndex( row )?.Focus( method ) == true )
                return;
        }

        _list.GetVisualAncestors()
            .Select( around => around.GetVisualDescendants().OfType<InputElement>().FirstOrDefault( CanStop ) )
            .FirstOrDefault( stop => stop is not null )
            ?.Focus( method );
    }

    private static bool CanStop( InputElement element ) => element is { Focusable: true, IsEffectivelyEnabled: true, IsEffectivelyVisible: true };
}
