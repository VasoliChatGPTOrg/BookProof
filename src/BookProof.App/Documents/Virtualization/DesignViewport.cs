using Avalonia.Threading;

namespace Vipl.BookProof.App.Documents.Virtualization;

/// <summary>Realizes visible paragraphs and keeps the reading anchor stable as estimates become measured heights.</summary>
internal sealed class DesignViewport : IDisposable
{
    private readonly DocumentFlowPanel _flow;
    private readonly ScrollViewer _scroll;
    private readonly double _overscan;
    private bool _queued;
    private readonly SuppressionScope _refreshing = new();
    private bool _disposed;
    private Vector _offset;
    private Size _viewport, _extent;

    internal DesignViewport( DocumentFlowPanel flow, ScrollViewer scroll, double overscan )
    {
        _flow = flow;
        _scroll = scroll;
        _overscan = overscan;
        scroll.ScrollChanged += OnScroll;
        flow.LayoutUpdated += OnLayout;
        flow.DetachedFromVisualTree += OnDetached;
        Queue();
    }

    private void OnScroll( object? sender, ScrollChangedEventArgs args ) => Queue();

    private void OnLayout( object? sender, EventArgs args ) => Queue();

    private void OnDetached( object? sender, VisualTreeAttachmentEventArgs args ) => Dispose();

    private void Queue()
    {
        if ( _queued || _disposed || _refreshing.Suppressed )
            return;
        _queued = true;
        Dispatcher.UIThread.Post( () =>
        {
            _queued = false;
            if ( !_disposed )
            {
                Refresh();
            }
        }, DispatcherPriority.Background );
    }

    private void Refresh()
    {
        if ( _scroll.Viewport.Height <= 0 || ( _offset == _scroll.Offset && _viewport == _scroll.Viewport && _extent == _scroll.Extent ) )
            return;
        var top = _scroll.Offset.Y;
        var height = _scroll.Viewport.Height;
        var start = top - height * _overscan;
        var end = top + height * ( 1 + _overscan );
        var positions = _flow.DeferredBlocks
            .Select( block => ( Block: block, Top: block.TranslatePoint( default, _flow )?.Y ) )
            .Where( item => item.Top is not null )
            .Select( item => ( item.Block, Top: item.Top!.Value ) )
            .ToArray();
        var anchor = positions.FirstOrDefault( item => item.Top + item.Block.Bounds.Height >= top );
        var changed = false;
        using ( _refreshing.Enter() )
        {
            foreach ( var ( block, y ) in positions )
            {
                if ( y + block.Bounds.Height >= start && y <= end )
                {
                    if ( block.Child is null )
                    {
                        block.Realize();
                        changed = true;
                    }
                }
                else
                {
                    changed |= block.Retire();
                }
            }
            if ( changed )
            {
                _flow.UpdateLayout();
                if ( anchor.Block?.TranslatePoint( default, _flow ) is { } moved )
                {
                    _scroll.Offset = new( _scroll.Offset.X, Math.Max( 0, top + moved.Y - anchor.Top ) );
                }
            }
            _offset = _scroll.Offset;
            _viewport = _scroll.Viewport;
            _extent = _scroll.Extent;
        }
    }

    public void Dispose()
    {
        if ( _disposed )
            return;
        _disposed = true;
        _scroll.ScrollChanged -= OnScroll;
        _flow.LayoutUpdated -= OnLayout;
        _flow.DetachedFromVisualTree -= OnDetached;
    }
}
