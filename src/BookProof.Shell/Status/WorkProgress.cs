namespace Vipl.BookProof.Shell.Status;

public enum WorkKind
{
    Opening, Refreshing, Validating, RenderingPdf, Searching, OptimizingStyles, LayingOutPrint, Printing
}

/// <summary>A long operation the status bar reports, with what cancels it.</summary>
public sealed record WorkActivity( string Label, Action Cancel, string? CancellationMessage = null );

/// <summary>
/// The long operations the status bar reports and cancels. Each kind reports only its newest run: a run that a newer one
/// replaced, or that was cancelled, ends without clearing or overwriting the report of the run after it.
/// </summary>
public sealed class WorkProgress
{
    private readonly Dictionary<WorkKind, ( long Run, WorkActivity Activity )> _running = [];
    private long _runs;
    private TaskCompletionSource? _idle;

    public event Action? Changed;

    /// <summary>The reported runs, oldest first.</summary>
    public IReadOnlyList<WorkActivity> Running => [ .. _running.Values
        .OrderBy( entry => entry.Run )
        .Select( entry => entry.Activity ) ];

    /// <summary>Reports a run of one kind, in place of any earlier run of that kind, until the returned scope ends.</summary>
    public IDisposable Begin( WorkKind kind, string label, Action cancel, string? cancellationMessage = null )
    {
        var run = ++ _runs;
        _running[ kind ] = ( run, new( label, cancel, cancellationMessage ) );
        Changed?.Invoke();
        return new Report( this, kind, run );
    }

    /// <summary>
    /// Completes once no run is reported: at once when none is, otherwise when the last reported run ends or is cancelled (TD-87,
    /// #640). Continuations run asynchronously, so a waiter never runs inside the report that ended.
    /// </summary>
    public Task WhenIdle() => _running.Count == 0 ? Task.CompletedTask : ( _idle ??= new( TaskCreationOptions.RunContinuationsAsynchronously ) ).Task;

    /// <summary>Whether a run of <paramref name="kind"/> is reported now.</summary>
    public bool IsRunning( WorkKind kind ) => _running.ContainsKey( kind );

    /// <summary>Cancels the reported run of one kind, which stops without applying results; false when none runs.</summary>
    public bool Cancel( WorkKind kind )
    {
        if ( !_running.Remove( kind, out var entry ) )
            return false;
        entry.Activity.Cancel();
        Changed?.Invoke();
        ReleaseIdleWaiters();
        return true;
    }

    /// <summary>A menu can outlive the run it names. Never redirect its click to the replacement.</summary>
    public bool Cancel( WorkActivity activity )
    {
        foreach ( var ( kind, entry ) in _running )
        {
            if ( ReferenceEquals( entry.Activity, activity ) )
                return Cancel( kind );
        }
        return false;
    }

    /// <summary>Cancels every reported run; their operations stop without applying results.</summary>
    public void CancelAll()
    {
        var running = Running;
        _running.Clear();
        foreach ( var activity in running )
        {
            activity.Cancel();
        }
        Changed?.Invoke();
        ReleaseIdleWaiters();
    }

    private void End( WorkKind kind, long run )
    {
        if ( !_running.TryGetValue( kind, out var entry ) || entry.Run != run )
            return;
        _running.Remove( kind );
        Changed?.Invoke();
        ReleaseIdleWaiters();
    }

    private void ReleaseIdleWaiters()
    {
        if ( _running.Count > 0 || _idle is not { } idle )
            return;
        _idle = null;
        idle.SetResult();
    }

    private sealed class Report( WorkProgress owner, WorkKind kind, long run ) : IDisposable
    {
        private bool _ended;

        public void Dispose()
        {
            if ( _ended )
                return;
            _ended = true;
            owner.End( kind, run );
        }
    }
}
