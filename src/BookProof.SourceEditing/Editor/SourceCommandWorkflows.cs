namespace Vipl.BookProof.SourceEditing;

/// <summary>
/// Owns the cancellation policy of the studio's source-changing command workflows (TD-80, proposed in #527): one
/// workflow runs at a time and the newest wins. Starting a workflow supersedes the one in progress, whose ticket stops
/// being current and whose token is cancelled; <see cref="RunAsync"/> ends a superseded workflow quietly.
/// </summary>
/// <remarks>
/// Only workflows that a command starts belong here: references, styles, proofing, automation, transforms, audit and the
/// content dialogs. Background or editor-assistance work, such as completion, live proofing or find, keeps its own
/// <see cref="LatestOperation"/>, so a keystroke cannot supersede a command's worker or dialog phase. Rebuilding the
/// workspace views and a workflow's own Cancel button end the current workflow through <see cref="Cancel"/>. Callers own
/// this coordinator on the UI dispatcher.
/// </remarks>
public sealed class SourceCommandWorkflows : IDisposable
{
    // Session: reset by Cancel.
    private readonly LatestOperation _current = new();

    /// <summary>Supersedes the workflow in progress and runs <paramref name="workflow"/> with a new ticket.</summary>
    public Task RunAsync( Func<LatestOperation.Ticket, Task> workflow ) => _current.RunAsync( workflow );

    /// <summary>Ends the workflow in progress, if any; its ticket stops being current.</summary>
    public void Cancel() => _current.Cancel();

    public void Dispose() => _current.Dispose();
}
