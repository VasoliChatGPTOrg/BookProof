using Avalonia.Automation;
using Avalonia.Layout;
using Vipl.BookProof.Shell.Status;

namespace Vipl.BookProof.Shell.Panels;

/// <summary>The status bar's report of the running operation, with a choice of which operation to cancel.</summary>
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
            ToolTip.SetTip( label, running.Count == 0 ? null : string.Join( Environment.NewLine, running.Select( item => item.Label ) ) );
            label.Text = running.Count switch
            {
                0 => "",
                1 => running[ 0 ].Label,
                _ => ControlsText.Format( ShellText.WorkWithOthers, running[ ^ 1 ].Label, running.Count - 1 )
            };
        }

        void Stop( WorkActivity activity )
        {
            if ( work.Cancel( activity ) )
            {
                report( activity.CancellationMessage ?? ShellText.RunningWorkCanceled );
            }
        }

        // Keep the original one-click behavior for concurrent background refreshes.
        void Cancel()
        {
            var running = work.Running;
            switch ( running.Count )
            {
                case 0:
                    return;
                case 1:
                    Stop( running[ 0 ] );
                    return;
            }
            if ( running.Any( item => item.CancellationMessage is not null ) )
            {
                var menu = new ContextMenu();
                foreach ( var activity in running )
                {
                    var item = new MenuItem
                    {
                        Header = ControlsText.Format( ShellText.SettingsChoice, ControlsText.Cancel, activity.Label )
                    };
                    item.Click += ( _, _ ) => Stop( activity );
                    menu.Items.Add( item );
                }
                var all = new MenuItem
                {
                    Header = ShellText.CancelRunningWork
                };
                all.Click += ( _, _ ) =>
                {
                    var stopped = running.Where( work.Cancel ).ToArray();
                    if ( stopped.Length > 0 )
                    {
                        report( stopped.Select( activity => activity.CancellationMessage ).FirstOrDefault( message => message is not null ) ?? ShellText.RunningWorkCanceled );
                    }
                };
                menu.Items.Add( all );
                OpenMenu( menu, cancel );
                return;
            }
            work.CancelAll();
            report( ShellText.RunningWorkCanceled );
        }
    }
}
