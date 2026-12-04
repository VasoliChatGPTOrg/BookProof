namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>The long operations of this window that the status bar reports and cancels.</summary>
    internal WorkProgress Work { get; } = new();

    private readonly ProgressBar _workProgressControl = new()
    {
        IsIndeterminate = true,
        Classes = { "studio-status-progress" }
    };

    private readonly TextBlock _workLabelControl = Text( "", "muted" );

    private readonly Button _workCancelControl = new()
    {
        Classes = { "studio-status-action" }
    };

    private readonly StackPanel _workStatusControl = new()
    {
        Orientation = Avalonia.Layout.Orientation.Horizontal,
        Classes = { "studio-status-work" },
        IsVisible = false
    };

    /// <summary>The status bar's report of the running operation, with the button that cancels every running operation.</summary>
    private StackPanel WorkStatus()
    {
        _workCancelControl.Content = UiText.Cancel;
        Avalonia.Automation.AutomationProperties.SetName( _workCancelControl, UiText.CancelRunningWork );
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

    /// <summary>Cancels every running operation; each stops without applying its results, so the workspace keeps what it shows.</summary>
    internal void CancelRunningWork()
    {
        if ( Work.Running.Count == 0 )
            return;
        Work.CancelAll();
        GlobalStatus.Text = UiText.RunningWorkCanceled;
    }
}
