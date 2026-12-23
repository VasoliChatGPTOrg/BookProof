using Avalonia.Input;
using Avalonia.Input.GestureRecognizers;
using Avalonia.VisualTree;

namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>
/// Two fingers on a page that takes the ink of one (#439). They move the page or zoom it, whichever they begin with. This is a recognizer because a zoom builds
/// the page anew, and the fingers stay with a recognizer when the page they touched is gone.
/// </summary>
internal sealed class InkPageGesture : GestureRecognizer
{
    private const int Fingers = 2;

    /// <summary>How far, in pixels, the fingers move together before the page moves with them.</summary>
    private const double MovingDistance = 10;

    /// <summary>The share by which their distance changes before they zoom.</summary>
    private const double ZoomingShare = .1;

    private readonly List<( IPointer Pointer, Point At )> _fingers = [];
    private TopLevel? _window;
    private ( Point Middle, double Distance ) _start;
    private IPointer? _reported;
    private ( ScrollViewer Page, Vector Offset )? _moving;
    private bool _zooming;

    /// <summary>Whether a finger that took part is still on the screen. The next finger joins it instead of drawing.</summary>
    public bool IsActive => _fingers.Count > 0;

    /// <summary>Takes a finger at its place in the window.</summary>
    public void Take( IPointer finger, Point at, TopLevel window )
    {
        if ( _fingers.Count == Fingers )
            return;
        _window = window;
        _fingers.Add( ( finger, at ) );
        Capture( finger );
        if ( _fingers.Count == Fingers )
        {
            _start = Measured();
        }
    }

    protected override void PointerPressed( PointerPressedEventArgs e )
    {
    }

    protected override void PointerMoved( PointerEventArgs e )
    {
        var index = _fingers.FindIndex( finger => finger.Pointer == e.Pointer );
        if ( index < 0 || _window is null )
            return;
        _fingers[ index ] = ( e.Pointer, e.GetPosition( _window ) );
        e.Handled = true;

        // The fingers report one after the other, so the first report shows them farther apart than they are. A finger that reports twice moves alone.
        var alone = _reported == e.Pointer;
        var both = _reported is not null && !alone;
        _reported = both ? null : e.Pointer;
        if ( _fingers.Count == Fingers && ( both || alone ) )
        {
            Follow( Measured(), _window );
        }
    }

    protected override void PointerReleased( PointerReleasedEventArgs e ) => Release( e.Pointer );

    protected override void PointerCaptureLost( IPointer pointer ) => Release( pointer );

    private void Follow( ( Point Middle, double Distance ) now, TopLevel window )
    {
        var scale = now.Distance / _start.Distance;
        if ( !_zooming && _moving is null )
        {
            _zooming = Math.Abs( scale - 1 ) > ZoomingShare;
            if ( !_zooming && Point.Distance( now.Middle, _start.Middle ) > MovingDistance && ( Target as Visual )?.FindAncestorOfType<ScrollViewer>() is { } page )
            {
                _moving = ( page, page.Offset );
            }
        }

        if ( _zooming )
        {
            Target?.RaiseEvent( new PinchEventArgs( scale, _start.Middle ) );
        }
        else if ( _moving is { } moving && window.TranslatePoint( _start.Middle, moving.Page ) is { } from && window.TranslatePoint( now.Middle, moving.Page ) is { } to )
        {
            moving.Page.Offset = moving.Offset + ( from - to );
        }
    }

    private void Release( IPointer pointer )
    {
        if ( _fingers.RemoveAll( finger => finger.Pointer == pointer ) == 0 )
            return;
        _reported = null;
        _moving = null;
        if ( !_zooming )
            return;
        _zooming = false;
        Target?.RaiseEvent( new PinchEndedEventArgs() );
    }

    private ( Point Middle, double Distance ) Measured()
    {
        var ( first, second ) = ( _fingers[ 0 ].At, _fingers[ 1 ].At );
        return ( ( first + second ) / 2, Math.Max( 1, Point.Distance( first, second ) ) );
    }
}
