using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using InkMode = Vipl.BookProof.DocumentSurfaces.DesignInkController.InkMode;

namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>
/// Reads the mouse, the pen and the fingers on the pages while a tool is on (#439). One contact draws or erases. Two fingers move or zoom the page, and once a pen
/// has touched it, fingers only do that, so a hand that rests on the page leaves no ink.
/// </summary>
internal sealed class InkContacts( DesignInkController tools )
{
    /// <summary>How near a stroke the eraser must come, in pixels beyond half the width of the stroke. A smaller move is still a click.</summary>
    private const double EraserReach = 6;

    /// <summary>The same for a fingertip, which hides the stroke it points at.</summary>
    private const double FingerReach = 17;

    /// <summary>A sample nearer than this to the one before it adds nothing that can be seen.</summary>
    private const double SmallestStep = .5;

    /// <summary>One contact from its press to its release, with its samples in the coordinates of the page.</summary>
    private sealed class Contact
    {
        private readonly ScrollViewer? _view;
        private readonly Vector _offset;

        public InkLayer Layer { get; }

        public IPointer Pointer { get; }

        public InkMode Mode { get; }

        public double Scale { get; }

        public List<InkPoint> Samples { get; } = [];

        public bool HasErased { get; set; }

        public Contact( InkLayer layer, IPointer pointer, InkMode mode, double scale )
        {
            ( Layer, Pointer, Mode, Scale ) = ( layer, pointer, mode, scale );
            _view = layer.FindAncestorOfType<ScrollViewer>();
            _offset = _view?.Offset ?? default;
            _view?.AddHandler( InputElement.ScrollGestureEvent, KeepStill, RoutingStrategies.Bubble, true );
        }

        /// <summary>Holds the page under the tool. It may still glide from a swipe, and a finger may still move it when the pen begins to write.</summary>
        private void KeepStill( object? sender, ScrollGestureEventArgs e )
        {
            e.ShouldEndScrollGesture = true;
            _view!.Offset = _offset;
        }

        /// <summary>Lets the page go and takes the line that was being drawn off it.</summary>
        public void End()
        {
            Layer.ShowTrace( null );
            _view?.RemoveHandler( InputElement.ScrollGestureEvent, KeepStill );
        }
    }

    private Contact? _contact;
    private InkPageGesture? _gesture;
    private bool _penInUse;

    public void Attach( InkLayer layer )
    {
        InkPageGesture gesture = new();
        layer.GestureRecognizers.Add( gesture );
        layer.PointerPressed += ( _, e ) => Press( layer, gesture, e );
        layer.PointerMoved += ( _, e ) => Continue( e );
        layer.PointerReleased += ( _, e ) => Release( e );
        layer.PointerCaptureLost += ( _, e ) => Lose( e.Pointer );
    }

    /// <summary>Drops the stroke in progress, because the tool has changed. The fingers draw again after the tools were off.</summary>
    public void Reset()
    {
        Drop();
        _penInUse &= tools.ActiveInkMode is not null;
    }

    private void Press( InkLayer layer, InkPageGesture gesture, PointerPressedEventArgs e )
    {
        var properties = e.GetCurrentPoint( layer ).Properties;
        var finger = e.Pointer.Type == PointerType.Touch;
        if ( tools.ActiveInkMode is not { } mode || !properties.IsLeftButtonPressed || finger && _penInUse && _contact is null )
            return;
        e.PreventGestureRecognition();
        e.Handled = true;
        if ( finger && TakesPart( layer, gesture, e ) )
            return;

        Drop();
        _penInUse |= e.Pointer.Type == PointerType.Pen;
        e.Pointer.Capture( layer );
        var at = e.GetPosition( layer );
        _contact = new( layer, e.Pointer, properties.IsEraser || properties.IsInverted ? InkMode.Eraser : mode, layer.Nearest( at )?.Scale ?? 1 );
        Follow( _contact, e );
    }

    /// <summary>Whether a finger does something else than draw: it joins the finger that is there already, or it is a hand beside the pen or the mouse.</summary>
    private bool TakesPart( InkLayer layer, InkPageGesture gesture, PointerPressedEventArgs e )
    {
        if ( TopLevel.GetTopLevel( layer ) is not { } window )
            return true;
        if ( _gesture is { IsActive: true } running )
        {
            running.Take( e.Pointer, e.GetPosition( window ), window );
            return true;
        }

        if ( _contact is not { } contact )
            return false;
        if ( contact.Pointer.Type != PointerType.Touch || contact.Layer != layer || layer.TranslatePoint( Place( contact.Samples[ ^ 1 ] ), window ) is not { } first )
            return true;
        Drop();
        _gesture = gesture;
        gesture.Take( contact.Pointer, first, window );
        gesture.Take( e.Pointer, e.GetPosition( window ), window );
        return true;
    }

    /// <summary>Goes on with the contact that an event belongs to; null when its pointer does not draw or erase.</summary>
    private Contact? Continue( PointerEventArgs e )
    {
        if ( _contact is not { } contact || contact.Pointer != e.Pointer )
            return null;
        e.PreventGestureRecognition();
        e.Handled = true;
        Follow( contact, e );
        return contact;
    }

    private void Release( PointerReleasedEventArgs e )
    {
        if ( Continue( e ) is not { } contact )
            return;
        Drop();
        tools.Finish( contact.Layer, contact.Mode, contact.Samples, contact.HasErased );
    }

    private void Lose( IPointer pointer )
    {
        if ( _contact?.Pointer == pointer )
        {
            Drop();
        }
    }

    private void Drop()
    {
        _contact?.End();
        _contact = null;
    }

    /// <summary>Adds what the contact has reported since the last event. Only a pen states how hard it is pressed.</summary>
    private void Follow( Contact contact, PointerEventArgs e )
    {
        foreach ( var point in e.GetIntermediatePoints( contact.Layer ) )
        {
            InkPoint sample = new( point.Position.X, point.Position.Y, e.Pointer.Type == PointerType.Pen ? point.Properties.Pressure : InkPoint.FullPressure );
            var last = contact.Samples.Count == 0 ? sample : contact.Samples[ ^ 1 ];
            if ( contact.Samples.Count > 0 && Point.Distance( Place( last ), Place( sample ) ) < ( contact.Mode == InkMode.Eraser ? EraserReach : SmallestStep ) )
                continue;
            contact.Samples.Add( sample );
            if ( contact.Mode == InkMode.Eraser )
            {
                contact.HasErased |= tools.Erase( contact.Layer, Place( last ), Place( sample ), e.Pointer.Type == PointerType.Touch ? FingerReach : EraserReach );
            }
        }

        if ( tools.BrushOf( contact.Mode ) is var ( tool, brush ) )
        {
            contact.Layer.ShowTrace( InkMark.Of( tool, brush, contact.Samples, contact.Scale ) );
        }
    }

    private static Point Place( InkPoint sample ) => new( sample.X, sample.Y );
}
