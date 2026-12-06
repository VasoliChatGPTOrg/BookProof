namespace Vipl.BookProof.App.Infrastructure;

// Callers own this coordinator on one dispatcher. Workers receive only the ticket's token.
internal sealed class LatestOperation : IDisposable
{
    private CancellationTokenSource? _source;
    private long _version;

    internal bool IsRunning => _source is { IsCancellationRequested: false };

    internal async Task RunAsync( Func<Ticket, Task> operation )
    {
        using var ticket = Begin();
        try
        {
            await operation( ticket ).ConfigureAwait(false);
        }
        catch ( OperationCanceledException ) when ( ticket.Token.IsCancellationRequested )
        {
        }
    }

    internal Ticket Begin()
    {
        Cancel();
        _source = new();
        return new( this, _version, _source.Token );
    }

    internal void Cancel()
    {
        _version ++;
        _source?.Cancel();
        _source?.Dispose();
        _source = null;
    }

    public void Dispose() => Cancel();

    internal readonly record struct Ticket( LatestOperation Owner, long Version, CancellationToken Token ) : IDisposable
    {
        internal bool IsCurrent => Owner._version == Version && !Token.IsCancellationRequested;

        public void Dispose()
        {
            if ( IsCurrent )
            {
                Owner.Cancel();
            }
        }
    }
}
