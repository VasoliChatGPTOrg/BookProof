using Avalonia.Input;
using Avalonia.Interactivity;
using IPointer = Avalonia.Input.IPointer;

namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>
/// Recognizes a plain click or tap on a displayed text: the main button or a finger goes down and up at one character, without a key and without
/// selecting text. A drag, a scroll, a held finger and a gesture another handler took keep their own meaning.
/// </summary>
public static class DesignTextClick
{
    /// <param name="display">The text that is clicked.</param>
    /// <param name="accepts">Whether clicks count now, asked when the pointer goes down and when it goes up.</param>
    /// <param name="answer">Takes the place of the click; false leaves the click to the handler attached after this one.</param>
    public static void Attach( SelectableTextBlock display, Func<bool> accepts, Func<Point, bool> answer )
    {
        ( IPointer Pointer, int Offset )? press = null;
        display.AddHandler( InputElement.PointerPressedEvent, RememberPress, RoutingStrategies.Tunnel, true );
        display.AddHandler( InputElement.HoldingEvent, ( _, _ ) => press = null, RoutingStrategies.Bubble, true );
        display.AddHandler( InputElement.PointerReleasedEvent, AnswerPress, RoutingStrategies.Bubble, true );
        return;

        void RememberPress( object? sender, PointerPressedEventArgs args ) =>
            press = args.KeyModifiers == KeyModifiers.None && args.GetCurrentPoint( display ).Properties.IsLeftButtonPressed && accepts()
                ? ( args.Pointer, DesignTextSelection.EditorOffsetAt( display, args.GetPosition( display ) ) ) : null;

        void AnswerPress( object? sender, PointerReleasedEventArgs args )
        {
            var pressed = press;
            press = null;
            if ( args.Handled || pressed is not { } start || start.Pointer != args.Pointer || args.InitialPressMouseButton != MouseButton.Left ||
                args.KeyModifiers != KeyModifiers.None || args.Pointer.Type == PointerType.Mouse && display.SelectionStart != display.SelectionEnd || !accepts() )
                return;
            var point = args.GetPosition( display );
            args.Handled = start.Offset == DesignTextSelection.EditorOffsetAt( display, point ) && answer( point );
        }
    }
}
