using Avalonia.Automation;
using Avalonia.Layout;
using Vipl.BookProof.Shell.Status;

namespace Vipl.BookProof.Shell.Panels;

/// <summary>The status bar's report of the running operation, with the button that cancels every running operation.</summary>
internal static class WorkIndicator
{
    public static StackPanel Create( INameScope names, WorkProgress work, Action<string> report )
    {
        var progress = RegisterControl( names, "StudioWorkProgress", new ProgressBar
        {
            IsIndeterminate = true,
            Classes = { StudioClasses.StatusProgress }
        } );
        var label = RegisterControl( names, "StudioWorkLabel", Text( "", StudioClasses.Muted ) );
        var cancel = RegisterControl( names, "StudioWorkCancel", new Button
        {
            Content = ControlsText.Cancel,
            Classes = { StudioClasses.StatusAction }
        } );
        AutomationProperties.SetName( cancel, ShellText.CancelRunningWork );
        cancel.Click += ( _, _ ) => Cancel();
        var root = RegisterControl( names, "StudioWork", new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Classes = { StudioClasses.StatusWork },
            IsVisible = false,
            Children = { progress, label, cancel }
        } );
        work.Changed += Show;
        return root;

        void Show()
        {
            var running = work.Running;
            root.IsVisible = running.Count > 0;
            label.Text = running.Count switch
            {
                0 => "",
                1 => running[ 0 ].Label,
                _ => ControlsText.Format( ShellText.WorkWithOthers, running[ ^ 1 ].Label, running.Count - 1 )
            };
        }

        // Each operation stops without applying its results, so the workspace keeps what it shows.
        void Cancel()
        {
            if ( work.Running.Count == 0 )
                return;
            work.CancelAll();
            report( ShellText.RunningWorkCanceled );
        }
    }
}
