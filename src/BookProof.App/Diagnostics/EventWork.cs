namespace Vipl.BookProof.App.Diagnostics;

/// <summary>
/// Starts asynchronous work from an event whose delegate returns void. It is the only place that leaves a task
/// unawaited: the task is observed, and a failure after its first await reaches the owner's failure report instead
/// of the dispatcher, which would treat it as fatal.
/// </summary>
internal sealed class EventWork( Action<Exception> report )
{
    /// <summary>Runs <paramref name="work"/> synchronously up to its first await, as an async handler would.</summary>
    internal void Start( Func<Task> work ) => _ = ObserveAsync( work );

    /// <summary>An event handler that starts <paramref name="work"/> for each raised event.</summary>
    internal EventHandler<T> Handler<T>( Func<T, Task> work ) => ( _, args ) => Start( () => work( args ) );

    private async Task ObserveAsync( Func<Task> work )
    {
        try
        {
            await work().ConfigureAwait(false);
        }
        catch ( Exception error )
        {
            report( error );
        }
    }
}
