using Avalonia.Threading;
using Microsoft.Extensions.Options;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.App.Editing;

/// <summary>One document view's delayed local style work; newer drafts cancel its worker before any result is adopted.</summary>
internal sealed class DraftStyleOptimizer( IOptions<StudioOptions> options ) : ISessionParticipant<EditingSession>
{
    private readonly LatestOperation _work = new();
    private readonly Dictionary<SourceBuffer, int> _revisions = [];
    private readonly HashSet<SourceBuffer> _pending = [];
    private EditingSession? _session;

    internal int TrackedBufferCount => _revisions.Count;

    internal event Action? RefreshRequested;

    void ISessionParticipant<EditingSession>.Activate( EditingSession session ) => _session = session;

    void ISessionParticipant<EditingSession>.OnChanged() => RefreshRequested?.Invoke();

    internal Task QueueAsync( Func<DraftStyleOptimization, bool> apply )
    {
        if ( _session is not { } session )
            return Task.CompletedTask;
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
                    var applied = await Dispatcher.UIThread.InvokeAsync( () => ticket.IsCurrent && apply( result ),
                        DispatcherPriority.Background );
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
    }

    public void Dispose()
    {
        RefreshRequested = null;
        _session = null;
        Reset();
        _work.Dispose();
    }
}
