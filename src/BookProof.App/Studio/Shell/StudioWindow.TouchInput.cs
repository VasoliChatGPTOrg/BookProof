using Avalonia.Input;
using Avalonia.Input.GestureRecognizers;
using Avalonia.Input.TextInput;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>
    /// Issue #573: pinching a Design or Code surface zooms the active document through the status zoom, as the slider
    /// and the zoom commands do; the zoom at the start of the pinch is scaled by the pinch.
    /// </summary>
    private void AttachTouchZoom( Control surface )
    {
        surface.GestureRecognizers.Add( new PinchGestureRecognizer() );
        double? pinchStart = null;
        surface.AddHandler( PinchEvent,
            ( _, e ) =>
        {
            if ( !ZoomSlider.IsEnabled )
                return;
            pinchStart ??= ZoomSlider.Value;
            ZoomSlider.Value = Math.Clamp( pinchStart.Value * e.Scale, ZoomSlider.Minimum, ZoomSlider.Maximum );
            e.Handled = true;
        } );
        surface.AddHandler( PinchEndedEvent, ( _, _ ) => pinchStart = null );
    }

    /// <summary>
    /// Issue #573: the on-screen keyboard of a touch screen writes markup in Code, so it neither capitalizes nor replaces
    /// words with suggestions.
    /// </summary>
    private static void DescribeCodeInput( AvaloniaEdit.TextEditor editor )
    {
        TextInputOptions.SetMultiline( editor.TextArea, true );
        TextInputOptions.SetAutoCapitalization( editor.TextArea, false );
        TextInputOptions.SetShowSuggestions( editor.TextArea, false );
    }
}
