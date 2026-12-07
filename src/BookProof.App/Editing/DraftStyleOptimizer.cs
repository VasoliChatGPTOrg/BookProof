using Microsoft.Extensions.Options;

namespace Vipl.BookProof.App.Editing;

/// <summary>One workspace's delayed local style work; newer drafts cancel its worker before any result is adopted.</summary>
internal sealed class DraftStyleOptimizer( IOptions<StudioOptions> options ) : IDisposable
{
    private readonly LatestOperation _work = new();
    private readonly Dictionary<SourceBuffer, int> _revisions = [];
    private readonly HashSet<SourceBuffer> _pending = [];
    private EditingSession? _session;

    internal int TrackedBufferCount => _revisions.Count;

    internal Task QueueAsync( EditingSession session, Func<DraftStyleOptimization, bool> apply )
    {
        if ( !ReferenceEquals( _session, session ) )
        {
            Reset();
            _session = session;
        }
        var current = session.Buffers.ToHashSet();
        foreach ( var retired in _revisions.Keys.Where( buffer => !current.Contains( buffer ) ).ToArray() )
        {
            _revisions.Remove( retired );
        }
        _pending.RemoveWhere( buffer => !current.Contains( buffer ) || !buffer.Modified || buffer.Error is not null );
        foreach ( var buffer in session.Buffers )
        {
            if ( _revisions.TryGetValue( buffer, out var previous ) && previous == buffer.Revision )
                continue;
            _revisions[ buffer ] = buffer.Revision;
            if ( buffer is { Modified: true, Side: BookSide.Revision, Error: null } )
            {
                _pending.Add( buffer );
            }
        }
        if ( _pending.Count != 0 )
            return _work.RunAsync( OptimizePendingAsync );
        _work.Cancel();
        return Task.CompletedTask;

        async Task OptimizePendingAsync( LatestOperation.Ticket ticket )
        {
            await Task.Delay( options.Value.Timing.StyleOptimizationMilliseconds, ticket.Token );
            foreach ( var buffer in _pending.ToArray() )
            {
                var result = await session.PreviewDraftStyleOptimizationAsync( buffer, ticket.Token );
                if ( !ticket.IsCurrent )
                    return;
                if ( result is not null )
                {
                    var applied = await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync( () => ticket.IsCurrent && apply( result ),
                        Avalonia.Threading.DispatcherPriority.Background );
                    if ( !ticket.IsCurrent )
                        return;
                    if ( !applied )
                        continue;
                    _revisions[ buffer ] = buffer.Revision;
                }
                _pending.Remove( buffer );
            }
        }
    }

    internal void Reset()
    {
        _work.Cancel();
        _pending.Clear();
        _revisions.Clear();
        _session = null;
    }

    public void Dispose()
    {
        Reset();
        _work.Dispose();
    }
}
