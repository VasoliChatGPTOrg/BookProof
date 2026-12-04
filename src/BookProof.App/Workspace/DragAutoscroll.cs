using Avalonia.Threading;
using Vipl.BookProof.App.Shell.Geometry;

namespace Vipl.BookProof.App.Workspace;

/// <summary>
/// Scrolls a viewer while a held pointer stays above or below it, one fixed step per tick, and reports every step with the
/// pointer's position so the drag that holds the pointer can extend its selection into the newly revealed content. It
/// stops when the drag ends or when the viewer leaves the visual tree.
/// </summary>
internal sealed class DragAutoscroll
{
    /// <summary>How often a pointer held outside the viewer scrolls it.</summary>
    internal static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds( 40 );

    /// <summary>How far each tick scrolls the viewer, in device-independent pixels.</summary>
    internal const double StepPixels = 20;

    private readonly ScrollViewer _viewer;
    private readonly Action<Point> _scrolled;
    private readonly DispatcherTimer _timer = new()
    {
        Interval = TickInterval
    };

    private Point _pointer;

    internal DragAutoscroll( ScrollViewer viewer, Action<Point> scrolled )
    {
        _viewer = viewer;
        _scrolled = scrolled;
        _timer.Tick += ( _, _ ) => Step();
        viewer.DetachedFromVisualTree += ( _, _ ) => Stop();
    }

    /// <summary>Starts scrolling whenever <paramref name="pointer"/>, relative to the viewer, is outside it.</summary>
    internal void Start( Point pointer )
    {
        _pointer = pointer;
        _timer.Start();
    }

    /// <summary>Follows the held pointer, relative to the viewer.</summary>
    internal void Track( Point pointer ) => _pointer = pointer;

    internal void Stop() => _timer.Stop();

    private void Step()
    {
        var direction = _pointer.Y < 0 ? - 1 : _pointer.Y >= _viewer.Bounds.Height ? 1 : 0;
        if ( direction == 0 )
            return;
        var offset = Math.Clamp( _viewer.Offset.Y + direction * StepPixels, 0, Math.Max( 0, _viewer.Extent.Height - _viewer.Viewport.Height ) );
        if ( LayoutValue.Unchanged( _viewer.Offset.Y, offset ) )
            return;
        _viewer.Offset = new( _viewer.Offset.X, offset );
        _viewer.UpdateLayout();
        _scrolled( _pointer );
    }
}
