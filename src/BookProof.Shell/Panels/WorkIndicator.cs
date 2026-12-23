using Avalonia.Automation;
using Avalonia.Layout;
using Vipl.BookProof.Shell.Status;

namespace Vipl.BookProof.Shell.Panels;

/// <summary>The status bar's report of the running operation, with the button that cancels every running operation.</summary>
internal static class WorkIndicator
{
    public static DockPanel Create( INameScope names, WorkProgress work, Action<string> report )
    {
        var progress = RegisterControl( names, "StudioWorkProgress", new ProgressBar
        {
            IsIndeterminate = true,
            Classes = { StudioClasses.StatusProgress }
        } );
        var label = RegisterControl( names, "StudioWorkLabel", Text( "", StudioClasses.Muted ) );
        var cancel = RegisterControl( names, "StudioWorkCancel", new Button
        {
            Content = new TextBlock
            {
                Text = ControlsText.Cancel,
                VerticalAlignment = VerticalAlignment.Center
            },
            Classes = { StudioClasses.StatusAction }
        } );
        AutomationProperties.SetName( cancel, ShellText.CancelRunningWork );
        DockPanel.SetDock( cancel, Dock.Right );
        label.TextTrimming = TextTrimming.CharacterEllipsis;
        cancel.Click += ( _, _ ) => Cancel();
        var root = RegisterControl( names, "StudioWork", new DockPanel
        {
            Classes = { StudioClasses.StatusWork },
            IsVisible = false,
            // The label is last, so it gives way when the bar is too short for the whole report.
            Children = { progress, cancel, label }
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
