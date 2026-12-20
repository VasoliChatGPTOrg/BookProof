namespace Vipl.BookProof.UI.Diagnostics;

/// <summary>
/// Starts asynchronous work from an event whose delegate returns void. It is the only place that leaves a task
/// unawaited: the task is observed, and a failure after its first await reaches the owner's failure report instead
/// of the dispatcher, which would treat it as fatal.
/// </summary>
public sealed class EventWork( Action<Exception> report )
{
    private readonly Lock _gate = new();
    private int _running;
    private TaskCompletionSource? _idle;

    /// <summary>Runs <paramref name="work"/> synchronously up to its first await, as an async handler would.</summary>
    public void Start( Func<Task> work ) => _ = ObserveAsync( work );

    /// <summary>Completes once no work started here is running, so a window's idle wait covers event handlers (TD-87, #640).</summary>
    public Task WhenIdle()
    {
        lock ( _gate )
        {
            return _running == 0 ? Task.CompletedTask : ( _idle ??= new( TaskCreationOptions.RunContinuationsAsynchronously ) ).Task;
        }
    }

    private async Task ObserveAsync( Func<Task> work )
    {
        lock ( _gate )
        {
            _running ++;
        }

        try
        {
            await work();
        }
        catch ( Exception error )
        {
            report( error );
        }
        finally
        {
            Finish();
        }
    }

    private void Finish()
    {
        TaskCompletionSource? idle;
        lock ( _gate )
        {
            if ( -- _running > 0 )
                return;
            idle = _idle;
            _idle = null;
        }

        idle?.SetResult();
    }
}
