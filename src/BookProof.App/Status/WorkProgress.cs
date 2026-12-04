namespace Vipl.BookProof.App.Status;

internal enum WorkKind
{
    Opening, Refreshing, Validating, RenderingPdf, Searching, OptimizingStyles
}

/// <summary>A long operation the status bar reports, with what cancels it.</summary>
internal sealed record WorkActivity( string Label, Action Cancel );

/// <summary>
/// The long operations the status bar reports and cancels. Each kind reports only its newest run: a run that a newer one
/// replaced, or that was cancelled, ends without clearing or overwriting the report of the run after it.
/// </summary>
internal sealed class WorkProgress
{
    private readonly Dictionary<WorkKind, ( long Run, WorkActivity Activity )> _running = [];
    private long _runs;

    internal event Action? Changed;

    /// <summary>The reported runs, oldest first.</summary>
    internal IReadOnlyList<WorkActivity> Running => [ .. _running.Values
        .OrderBy( entry => entry.Run )
        .Select( entry => entry.Activity ) ];

    /// <summary>Reports a run of one kind, in place of any earlier run of that kind, until the returned scope ends.</summary>
    internal IDisposable Begin( WorkKind kind, string label, Action cancel )
    {
        var run = ++ _runs;
        _running[ kind ] = ( run, new( label, cancel ) );
        Changed?.Invoke();
        return new Report( this, kind, run );
    }

    /// <summary>Whether a run of <paramref name="kind"/> is reported now.</summary>
    internal bool IsRunning( WorkKind kind ) => _running.ContainsKey( kind );

    /// <summary>Cancels the reported run of one kind, which stops without applying results; false when none runs.</summary>
    internal bool Cancel( WorkKind kind )
    {
        if ( !_running.Remove( kind, out var entry ) )
            return false;
        entry.Activity.Cancel();
        Changed?.Invoke();
        return true;
    }

    /// <summary>Cancels every reported run; their operations stop without applying results.</summary>
    internal void CancelAll()
    {
        var running = Running;
        _running.Clear();
        foreach ( var activity in running )
        {
            activity.Cancel();
        }
        Changed?.Invoke();
    }

    private void End( WorkKind kind, long run )
    {
        if ( !_running.TryGetValue( kind, out var entry ) || entry.Run != run )
            return;
        _running.Remove( kind );
        Changed?.Invoke();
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
