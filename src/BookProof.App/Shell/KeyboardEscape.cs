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

    private static void Escape( Control window, KeyEventArgs e )
    {
        if ( e.Key != Key.Tab || !e.KeyModifiers.HasFlag( KeyModifiers.Control ) || TopLevel.GetTopLevel( window )?.FocusManager is not { } focus )
            return;
        if ( focus.GetFocusedElement() is not Visual focused || !KeepsTab( focused ) )
            return;
        var direction = e.KeyModifiers.HasFlag( KeyModifiers.Shift ) ? NavigationDirection.Previous : NavigationDirection.Next;
        if ( focus.FindNextElement( direction ) is InputElement next )
        {
            next.Focus( NavigationMethod.Tab );
            e.Handled = true;
        }
    }

    private static bool KeepsTab( Visual focused ) => focused is TextBox { AcceptsTab: true } || focused.GetSelfAndVisualAncestors().OfType<SourceTextArea>().Any();
}
