namespace Vipl.BookProof.Modules;

/// <summary>
/// Owns the most recent request on one workspace dispatcher. Workers receive the token.
/// Only the owning dispatcher starts, cancels and disposes requests or checks ticket currency.
/// </summary>
public sealed class LatestOperation : IDisposable
{
    private CancellationTokenSource? _source;
    private bool _disposed;

    public bool IsRunning => _source is not null;

    public async Task RunAsync( Func<Ticket, Task> operation )
    {
        using var ticket = Begin();
        if ( !ticket.IsCurrent )
            return;
        try
        {
            await operation( ticket );
        }
        catch ( OperationCanceledException ) when ( ticket.Token.IsCancellationRequested )
        {
        }
    }

    /// <summary>A synchronous cancellation callback can supersede this request before Begin returns.</summary>
    public Ticket Begin()
    {
        ObjectDisposedException.ThrowIf( _disposed, this );
        CancellationTokenSource source = new();
        Ticket ticket = new( this, source.Token );
        try
        {
            Replace( source );
            return ticket;
        }
        catch
        {
            ticket.Dispose();
            throw;
        }
    }

    public void Cancel() => Replace( null );

    public void Dispose()
    {
        _disposed = true;
        Cancel();
    }

    private void Replace( CancellationTokenSource? next )
    {
        // Publish ownership before invoking callbacks. A callback may replace it again.
        using var previous = _source;
        _source = next;
        previous?.Cancel();
    }

    /// <summary>Only the current ticket may publish results or end the active request.</summary>
    public readonly struct Ticket : IDisposable
    {
        private readonly LatestOperation? _owner;

        internal Ticket( LatestOperation owner, CancellationToken token )
        {
            _owner = owner;
            Token = token;
        }

        public CancellationToken Token { get; }

        public bool IsCurrent => _owner?._source?.Token == Token;

        public void Dispose()
        {
            if ( IsCurrent )
            {
                _owner!.Cancel();
            }
        }
    }
}
