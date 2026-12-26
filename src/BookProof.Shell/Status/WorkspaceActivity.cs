using System.Runtime.CompilerServices;
using Vipl.BookProof.UI.Diagnostics;

namespace Vipl.BookProof.Shell.Status;

/// <summary>
/// The work of one workspace that a wait covers (TD-87, #640): the commands and navigations that the interface started, event
/// handlers, the operations that the status bar reports and the background work that features register. An idle workspace has none
/// of them running. A settled one also owes no delayed follow-up of an edit or a move.
/// </summary>
public sealed class WorkspaceActivity( WorkProgress reported, EventWork events, Func<Task> command )
{
    private readonly List<Task> _started = [];
    private readonly List<( Func<Task> Pending, string Name )> _background = [];
    private readonly List<Func<Task>> _followUps = [];

    /// <summary>
    /// Remembers a command or navigation that the interface started until it returns, so that <see cref="WhenIdleAsync"/> waits
    /// for it: a shortcut, a floating tool window, a file block, a follow-up command, a diagnostic row, a DOM inspector item, a
    /// CSS rule link or a resource preview starts work outside the router's own last execution.
    /// </summary>
    public Task Track( Task work )
    {
        _started.RemoveAll( started => started.IsCompleted );
        if ( !work.IsCompleted )
        {
            _started.Add( work );
        }

        return work;
    }

    /// <summary>
    /// Lets <see cref="WhenIdleAsync"/> wait for the latest background work of a feature, such as a search that a document
    /// change queues again; the owner registers it once while the workspace is built.
    /// </summary>
    public void WaitWhenIdle( Func<Task> pending, [ CallerArgumentExpression( nameof( pending ) ) ] string name = "" ) => _background.Add( ( pending, name ) );

    /// <summary>
    /// What <see cref="WhenIdleAsync"/> waits for now, for a diagnostic log and not for the interface (#575): a packaged application that
    /// stops on a phone leaves no other trace of the work that did not end. Background work has the expression its owner registered.
    /// </summary>
    public IReadOnlyList<string> Pending
    {
        get
        {
            List<string> pending = [];
            Add( command().IsCompleted, "command" );
            Add( _started.All( work => work.IsCompleted ), "started command or navigation" );
            Add( events.WhenIdle().IsCompleted, "event handler" );
            pending.AddRange( _background.Where( work => !work.Pending().IsCompleted ).Select( work => work.Name ) );
            pending.AddRange( reported.Running.Select( work => work.Label ) );
            return pending;

            void Add( bool ended, string name )
            {
                if ( !ended )
                {
                    pending.Add( name );
                }
            }
        }
    }

    /// <summary>
    /// Lets <see cref="WhenSettledAsync"/> wait for the latest delayed follow-up of a feature; the owner registers it once
    /// while the workspace is built.
    /// </summary>
    public void WaitWhenSettled( Func<Task> pending ) => _followUps.Add( pending );

    /// <summary>
    /// Completes once every tracked command or navigation and every event handler has returned, no registered background work
    /// is pending and no operation the status bar reports is running. A command can start a reported operation and an operation
    /// can run a command, so all are checked again until none runs. Whoever awaited a command observes its failure; this wait
    /// only waits.
    /// </summary>
    public async Task WhenIdleAsync()
    {
        while ( true )
        {
            _started.RemoveAll( work => work.IsCompleted );
            Task[] background = [ .. _background.Select( work => work.Pending() ) ];
            if ( _started.Count == 0 && command().IsCompleted && background.All( work => work.IsCompleted ) && events.WhenIdle().IsCompleted && reported.WhenIdle().IsCompleted )
                return;
            await Task.WhenAll( [ .. _started, command(), .. background ] ).ConfigureAwait( ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing );
            await events.WhenIdle();
            await reported.WhenIdle();
        }
    }

    /// <summary>
    /// Completes once the workspace is idle and no feature still owes the delayed follow-up of an edit or a move: the position
    /// status, typing completion, live proofing, the draft review or the style pass. <see cref="WhenIdleAsync"/> leaves these
    /// out, so a command wait does not take their delays. A follow-up can start a command or queue another follow-up, so both
    /// are checked again until none is pending. Nothing else awaits a follow-up, so this wait reports its failure.
    /// </summary>
    public async Task WhenSettledAsync()
    {
        while ( true )
        {
            await WhenIdleAsync();
            Task[] followUps = [ .. _followUps.Select( pending => pending() ) ];
            if ( followUps.All( work => work.IsCompletedSuccessfully ) )
                return;
            await Task.WhenAll( followUps );
        }
    }
}
