using Avalonia.Input;

namespace Vipl.BookProof.UI.Controls;

/// <summary>
/// Drags something by its header with the primary button, a pen or a finger. A drag starts once the pointer has moved further than a click does and ends with a drop where it is released. A drag that loses the
/// pointer ends without one. Positions are those of <paramref name="target"/>, also while it stands in another window than the header.
/// </summary>
public sealed class HeaderDrag( Visual target )
{
    /// <summary>Pointer travel, in device-independent pixels, before a press becomes a drag.</summary>
    private const double Threshold = 8;

    private Point? _start;
    private bool _dragging;

    public Func<bool>? CanStart { get; init; }

    public Action? Pressed { get; init; }

    public Action? Clicked { get; init; }

    /// <summary>Every move of a drag; null while the pointer has no target.</summary>
    public Action<Point?>? Moved { get; init; }

    public Action? Ended { get; init; }

    public Action<Point?>? Dropped { get; init; }

    /// <summary>The window of its own that the header stands in. What it covers is no target, because the reader cannot see it.</summary>
    public Func<Visual?>? Cover { get; init; }

    public void Attach( Control handle )
    {
        handle.PointerPressed += ( _, e ) =>
        {
            if ( CanStart?.Invoke() == false || !e.GetCurrentPoint( handle ).Properties.IsLeftButtonPressed )
                return;
            _start = e.GetPosition( target );
            _dragging = false;
            e.Pointer.Capture( handle );
            Pressed?.Invoke();
            e.Handled = true;
        };
        handle.PointerMoved += ( _, e ) =>
        {
            if ( _start is not { } start )
                return;
            var travel = e.GetPosition( target ) - start;
            _dragging |= Math.Abs( travel.X ) + Math.Abs( travel.Y ) > Threshold;
            if ( _dragging )
            {
                Moved?.Invoke( Place( e ) );
            }
        };
        handle.PointerReleased += ( _, e ) =>
        {
            if ( _start is null )
                return;
            var ( dragged, place ) = ( _dragging, Place( e ) );
            End();
            e.Pointer.Capture( null );
            e.Handled = true;
            if ( dragged )
            {
                Dropped?.Invoke( place );
            }
            else
            {
                Clicked?.Invoke();
            }
        };
        handle.PointerCaptureLost += ( _, _ ) => End();
    }

    private Point? Place( PointerEventArgs e ) => Cover?.Invoke() is { } cover && new Rect( cover.Bounds.Size ).Contains( e.GetPosition( cover ) ) ? null : e.GetPosition( target );

    private void End()
    {
        _start = null;
        _dragging = false;
        Ended?.Invoke();
    }
}
