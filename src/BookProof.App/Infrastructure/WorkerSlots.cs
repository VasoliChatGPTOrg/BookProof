namespace Vipl.BookProof.App.Infrastructure;

/// <summary>
/// Limits how many background jobs run at once. The owner may retire the slots while jobs still hold them: work that
/// returns a slot afterwards is unaffected, and the last returned slot releases the semaphore.
/// </summary>
internal sealed class WorkerSlots( int count ) : IDisposable
{
    private readonly SemaphoreSlim _slots = new( count, count );
    private readonly Lock _gate = new();
    private bool _retired;

    /// <summary>Whether the owner retired the slots.</summary>
    internal bool Retired
    {
        get
        {
            lock ( _gate )
            {
                return _retired;
            }
        }
    }

    /// <summary>Waits for a free slot; dispose the returned slot once, when the job really ends.</summary>
    internal async Task<IDisposable> EnterAsync( CancellationToken ct )
    {
        ObjectDisposedException.ThrowIf( Retired, this );
        await _slots.WaitAsync( ct ).ConfigureAwait( false );
        return new Slot( this );
    }

    private void Return()
    {
        lock ( _gate )
        {
            _slots.Release();
            ReleaseWhenIdle();
        }
    }

    public void Dispose()
    {
        lock ( _gate )
        {
            _retired = true;
            ReleaseWhenIdle();
        }
    }

    private void ReleaseWhenIdle()
    {
        if ( _retired && _slots.CurrentCount == count )
        {
            _slots.Dispose();
        }
    }

    private sealed class Slot( WorkerSlots owner ) : IDisposable
    {
        private Action? _return = owner.Return;

        public void Dispose() => Interlocked.Exchange( ref _return, null )?.Invoke();
    }
}
