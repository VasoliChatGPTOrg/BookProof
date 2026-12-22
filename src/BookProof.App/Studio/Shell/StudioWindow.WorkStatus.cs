using Avalonia.Automation;
using Avalonia.Layout;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>The long operations of this window that the status bar reports and cancels.</summary>
    private WorkProgress Work { get; } = new();

    // Window: the commands and navigations started from the interface that have not returned yet.
    private readonly List<Task> _started = [];

    // Window: the background work that features start outside commands and event handlers, registered once by its owner.
    private readonly List<Func<Task>> _background = [];

    // Window: what features do by themselves a while after an edit or a move, registered once by its owner.
    private readonly List<Func<Task>> _followUps = [];

    private readonly ProgressBar _workProgressControl = new()
    {
        IsIndeterminate = true,
        Classes = { StudioClasses.StatusProgress }
    };

    private readonly TextBlock _workLabelControl = Text( "", StudioClasses.Muted );

    private readonly Button _workCancelControl = new()
    {
        Classes = { StudioClasses.StatusAction }
    };

    private readonly StackPanel _workStatusControl = new()
    {
        Orientation = Orientation.Horizontal,
        Classes = { StudioClasses.StatusWork },
        IsVisible = false
    };

    private StatusPanel BuildStatus()
    {
        StatusPanel status = new( _names,
            _runtime.StatusItems,
            Mockup,
            FindingsText.ValidationPending,
            Announcer.Region,
            // Code, Split and Design belong to each pane's own header; the status bar keeps synchronization only.
            Row( SyncStatusButton() ),
            WorkStatus() );
        Track( "validation", status.ValidationStatus );
        status.SaveState.Bind( TextBlock.TextProperty, SaveLabel.GetObservable( TextBlock.TextProperty ) );
        // AttachActions wires the click once for every tracked button, including the status bar.
        Track( "drafts", status.Drafts );
        Track( "toggle-panel:issues", status.Issues );
        Track( "zoom-reset", status.ResetZoom );
        return status;
    }

    /// <summary>The status bar's report of the running operation, with the button that cancels every running operation.</summary>
    private StackPanel WorkStatus()
    {
        _workCancelControl.Content = ControlsText.Cancel;
        AutomationProperties.SetName( _workCancelControl, UiText.CancelRunningWork );
        _workCancelControl.Click += ( _, _ ) => CancelRunningWork();
        _workStatusControl.Children.AddRange( [ Named( "StudioWorkProgress", _workProgressControl ), Named( "StudioWorkLabel", _workLabelControl ), Named( "StudioWorkCancel", _workCancelControl ) ] );
        Work.Changed += ShowRunningWork;
        return Named( "StudioWork", _workStatusControl );
    }

    private void ShowRunningWork()
    {
        var running = Work.Running;
        _workStatusControl.IsVisible = running.Count > 0;
        _workLabelControl.Text = running.Count switch
        {
            0 => "",
            1 => running[ 0 ].Label,
            _ => UiText.Format( UiText.WorkWithOthers, running[ ^ 1 ].Label, running.Count - 1 )
        };
    }

    /// <summary>
    /// Completes once every tracked command or navigation and every event handler has returned, no registered background work
    /// is pending and no operation the status bar reports is running (TD-87, #640). A command can start a reported operation
    /// and an operation can run a command, so all are checked again until none runs. Whoever awaited a command observes its
    /// failure; this wait only waits.
    /// </summary>
    internal async Task WhenIdleAsync()
    {
        while ( true )
        {
            _started.RemoveAll( work => work.IsCompleted );
            Task[] background = [ .. _background.Select( pending => pending() ) ];
            if ( _started.Count == 0 && CommandTask.IsCompleted && background.All( work => work.IsCompleted ) && Events.WhenIdle().IsCompleted && Work.WhenIdle().IsCompleted )
                return;
            await Task.WhenAll( [ .. _started, CommandTask, .. background ] ).ConfigureAwait( ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing );
            await Events.WhenIdle();
            await Work.WhenIdle();
        }
    }

    /// <summary>
    /// Remembers a command or navigation that the interface started until it returns, so that <see cref="WhenIdleAsync"/> waits
    /// for it: a shortcut, a floating tool window, a file block, a follow-up command, a diagnostic row, a DOM inspector item, a
    /// CSS rule link or a resource preview starts work outside the router's own last execution.
    /// </summary>
    private Task TrackStarted( Task work )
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
    /// change queues again; the owner registers it once while the window is built.
    /// </summary>
    private void WaitWhenIdle( Func<Task> pending ) => _background.Add( pending );

    /// <summary>
    /// Completes once the window is idle and no feature still owes the delayed follow-up of an edit or a move: the position
    /// status, typing completion, live proofing, the draft review or the style pass (TD-87, #640). <see cref="WhenIdleAsync"/>
    /// leaves these out, so a command wait does not take their delays. A follow-up can start a command or queue another
    /// follow-up, so both are checked again until none is pending. Nothing else awaits a follow-up, so this wait reports
    /// its failure.
    /// </summary>
    internal async Task WhenSettledAsync()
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

    /// <summary>
    /// Lets <see cref="WhenSettledAsync"/> wait for the latest delayed follow-up of a feature; the owner registers it once
    /// while the window is built.
    /// </summary>
    internal void WaitWhenSettled( Func<Task> pending ) => _followUps.Add( pending );

    /// <summary>Cancels every running operation; each stops without applying its results, so the workspace keeps what it shows.</summary>
    private void CancelRunningWork()
    {
        if ( Work.Running.Count == 0 )
            return;
        Work.CancelAll();
        GlobalStatus.Text = UiText.RunningWorkCanceled;
    }
}
