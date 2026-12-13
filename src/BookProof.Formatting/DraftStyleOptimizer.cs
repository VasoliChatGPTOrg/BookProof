using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Formatting;

/// <summary>One document view's delayed local style work; newer drafts cancel its worker before any result is adopted.</summary>
public sealed class DraftStyleOptimizer( IDraftStyleScheduler scheduler ) : ISessionParticipant<EditingSession>
{
    private readonly LatestOperation _work = new();
    private readonly Dictionary<SourceBuffer, int> _revisions = [];
    private readonly HashSet<SourceBuffer> _pending = [];
    private EditingSession? _session;

    public int TrackedBufferCount => _revisions.Count;

    public event Action? RefreshRequested;

    void ISessionParticipant<EditingSession>.Activate( EditingSession session ) => _session = session;

    void ISessionParticipant<EditingSession>.OnChanged()
    {
        if ( _session is not { } session )
            return;
        Prune( session );
        RefreshRequested?.Invoke();
    }

    private void Prune( EditingSession session )
    {
        var current = session.Buffers.ToHashSet();
        foreach ( var retired in _revisions.Keys.Where( buffer => !current.Contains( buffer ) ).ToArray() )
        {
            _revisions.Remove( retired );
        }
        _pending.RemoveWhere( buffer => !current.Contains( buffer ) || !buffer.Modified || buffer.Error is not null );
        if ( _work.IsRunning && ( _pending.Count == 0 || _pending.Any( buffer => buffer.Revision != _revisions[ buffer ] ) ) )
        {
            _work.Cancel();
        }
    }

    public Task QueueAsync( Func<DraftStyleOptimization, bool> apply )
    {
        if ( _session is not { } session )
            return Task.CompletedTask;
        Prune( session );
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
            await scheduler.WaitAsync( ticket.Token );
            foreach ( var buffer in _pending.ToArray() )
            {
                if ( !ticket.IsCurrent )
                    return;
                if ( !_revisions.TryGetValue( buffer, out var revision ) || revision != buffer.Revision )
                    continue;
                var version = session.ChangeVersion;
                var result = await session.PreviewDraftStyleOptimizationAsync( buffer, ticket.Token );
                if ( !ticket.IsCurrent )
                    return;
                if ( result is not null )
                {
                    // A queued editor callback may run before the session notification for a later edit.
                    var applied = await scheduler.DispatchAsync( () => ticket.IsCurrent && session.ChangeVersion == version &&
                        buffer.Revision == revision && ReferenceEquals( buffer, session.FindBuffer( buffer.Side, buffer.Path ) ) && apply( result ) );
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

    public void Reset()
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
