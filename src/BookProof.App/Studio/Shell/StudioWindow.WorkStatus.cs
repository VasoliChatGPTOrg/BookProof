using Avalonia.Automation;
using Avalonia.Layout;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>The long operations of this window that the status bar reports and cancels.</summary>
    private WorkProgress Work { get; } = new();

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
    /// Completes once the last command has returned and no operation the status bar reports is running (TD-87, #640). A command
    /// can start a reported operation and an operation can run a command, so both are checked again until neither runs. Whoever
    /// awaited a command observes its failure; this wait only waits.
    /// </summary>
    internal async Task WhenIdleAsync()
    {
        while ( !CommandTask.IsCompleted || !Work.WhenIdle().IsCompleted )
        {
            await CommandTask.ConfigureAwait( ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing );
            await Work.WhenIdle();
        }
    }

    /// <summary>Cancels every running operation; each stops without applying its results, so the workspace keeps what it shows.</summary>
    private void CancelRunningWork()
    {
        if ( Work.Running.Count == 0 )
            return;
        Work.CancelAll();
        GlobalStatus.Text = UiText.RunningWorkCanceled;
    }
}
