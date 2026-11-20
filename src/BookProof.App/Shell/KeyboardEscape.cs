using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using SourceTextArea = AvaloniaEdit.Editing.TextArea;

namespace BookProof.App.Shell;

/// <summary>
/// Ctrl+Tab and Ctrl+Shift+Tab move focus out of controls that keep Tab for indentation, such as the Code editors,
/// so keyboard users are never trapped in a text area (WCAG 2.1.2) while Tab still indents there.
/// </summary>
internal static class KeyboardEscape
{
    internal static void Attach( TopLevel window ) => window.AddHandler( InputElement.KeyDownEvent, ( _, e ) =>
    {
        if ( e.Key != Key.Tab || !e.KeyModifiers.HasFlag( KeyModifiers.Control ) || window.FocusManager?.GetFocusedElement() is not Visual focused || !KeepsTab( focused ) )
            return;
        var direction = e.KeyModifiers.HasFlag( KeyModifiers.Shift ) ? NavigationDirection.Previous : NavigationDirection.Next;
        if ( KeyboardNavigationHandler.GetNext( ( IInputElement ) focused, direction ) is InputElement next )
        {
            next.Focus( NavigationMethod.Tab );
            e.Handled = true;
        }
    }, RoutingStrategies.Tunnel );

    private static bool KeepsTab( Visual focused ) => focused is TextBox { AcceptsTab: true } || focused.GetSelfAndVisualAncestors().OfType<SourceTextArea>().Any();
}
