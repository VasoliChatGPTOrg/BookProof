using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using SourceTextArea = AvaloniaEdit.Editing.TextArea;

namespace Vipl.BookProof.App.Shell;

/// <summary>
/// Ctrl+Tab and Ctrl+Shift+Tab move focus out of controls that keep Tab for indentation, such as the Code editors,
/// so keyboard users are never trapped in a text area (WCAG 2.1.2) while Tab still indents there.
/// </summary>
internal static class KeyboardEscape
{
    internal static void Attach( Control window ) => window.AddHandler( InputElement.KeyDownEvent, ( _, e ) => Escape( window, e ), RoutingStrategies.Tunnel );

    /// <summary>F6 skips the remaining tab stops in a region. Use the live layout so hidden panes never receive focus.</summary>
    internal static void AttachRegions( Control window, params Control[] regions )
    {
        window.AddHandler( InputElement.KeyDownEvent, Move, RoutingStrategies.Tunnel );
        return;

        void Move( object? sender, KeyEventArgs e )
        {
            if ( e.Key != Key.F6 || e.KeyModifiers is not ( KeyModifiers.None or KeyModifiers.Shift ) )
                return;

            var current = Array.FindIndex( regions, region => region.IsKeyboardFocusWithin );
            if ( current < 0 )
                return;

            var step = e.KeyModifiers == KeyModifiers.Shift ? - 1 : 1;
            for ( var distance = 1; distance < regions.Length; distance ++ )
            {
                var index = ( current + distance * step + regions.Length ) % regions.Length;
                if ( !FocusRegion( regions[ index ] ) )
                    continue;

                e.Handled = true;
                return;
            }
        }
    }

    private static bool FocusRegion( Control region )
    {
        if ( !region.IsEffectivelyVisible || !region.IsEffectivelyEnabled )
            return false;

        if ( region is TabControl { SelectedItem: TabItem selected } && selected.Focus( NavigationMethod.Tab ) )
            return true;

        foreach ( var control in region.GetVisualDescendants().OfType<Control>() )
        {
            if ( control is { Focusable: true, IsEffectivelyVisible: true, IsEffectivelyEnabled: true } and not TabItem { IsSelected: false }
                && control.Focus( NavigationMethod.Tab ) )
                return true;
        }
        return false;
    }

    private static void Escape( Control window, KeyEventArgs e )
    {
        if ( e.Key != Key.Tab || !e.KeyModifiers.HasFlag( KeyModifiers.Control ) || TopLevel.GetTopLevel( window )?.FocusManager is not { } focus )
            return;
        if ( focus.GetFocusedElement() is not Visual focused || !KeepsTab( focused ) )
            return;
        var direction = e.KeyModifiers.HasFlag( KeyModifiers.Shift ) ? NavigationDirection.Previous : NavigationDirection.Next;
        if ( focus.FindNextElement( direction ) is not InputElement next )
            return;
        next.Focus( NavigationMethod.Tab );
        e.Handled = true;
    }

    private static bool KeepsTab( Visual focused ) => focused is TextBox { AcceptsTab: true } || focused.GetSelfAndVisualAncestors().OfType<SourceTextArea>().Any();
}
