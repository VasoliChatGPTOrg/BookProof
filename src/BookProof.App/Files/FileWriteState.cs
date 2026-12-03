namespace Vipl.BookProof.App.Files;

internal enum FileWrite
{
    Project, Revision, Report, StyleLibrary, ProofingDictionary
}

/// <summary>
/// Owns the single active file write and the last failure of each write kind, so save, export and report
/// commands share one gate and one source for their busy and retry states.
/// </summary>
internal sealed class FileWriteState
{
    private readonly Dictionary<FileWrite, string> _failures = [];

    internal FileWrite? Active { get; private set; }

    internal Task? Pending { get; private set; }

    internal bool InProgress => Active is not null;

    internal string? FailureFor( FileWrite kind ) => _failures.GetValueOrDefault( kind );

    internal void RecordFailure( FileWrite kind, string message ) => _failures[ kind ] = message;

    internal void ClearFailure( FileWrite kind ) => _failures.Remove( kind );

    internal void ClearFailures() => _failures.Clear();

    /// <summary>
    /// Marks the write active before it starts, so the work observes its own busy state, and returns the task
    /// that completes when the work ends. The work calls <see cref="End"/> before restoring inputs.
    /// </summary>
    internal Task Begin( FileWrite kind, Func<Task> work )
    {
        var started = new TaskCompletionSource<Task>( TaskCreationOptions.RunContinuationsAsynchronously );
        var completion = Pending = started.Task.Unwrap();
        Active = kind;
        _failures.Remove( kind );
        started.SetResult( work() );
        return completion;
    }

    internal void End()
    {
        Active = null;
        Pending = null;
    }
}
