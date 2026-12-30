using Avalonia.Automation;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Shell.Dialogs;

/// <summary>Displays the same transaction snapshot as the History dialog in the current window.</summary>
internal static class HistoryPanel
{
    public static PanelView<Control> Create( PanelHost<INameScope, Button> host )
    {
        var summary = Text( string.Empty );
        var undo = Text( string.Empty );
        var redo = Text( string.Empty );
        foreach ( var text in new[] { summary, undo, redo } )
        {
            text.TextWrapping = TextWrapping.Wrap;
        }

        var drafts = new ListBox
        {
            Classes = { StudioClasses.HistoryDrafts }
        };
        AutomationProperties.SetName( drafts, ShellText.DraftHistory );
        var panel = RegisterControl( host.Names, "StudioHistoryPanel", new StackPanel() );
        panel.Children.AddRange( [ summary,
            WrappingRow( Text( ShellText.Undo ), undo ),
            WrappingRow( Text( ShellText.Redo ), redo ),
            drafts,
            WrappingRow( host.Command( "undo", ShellText.Undo, "undo" ), host.Command( "redo", ShellText.Redo, "redo" ), host.Command( "history", ShellText.History, "history" ) ) ] );
        return new( panel, _ => Refresh() );

        void Refresh()
        {
            var session = host.Session();
            if ( session.Project.After is null )
            {
                summary.Text = ControlsText.OpenARevisionEPUBFirst;
                undo.Text = redo.Text = ShellText.HistoryEmpty;
                drafts.ItemsSource = Array.Empty<string>();
                return;
            }

            var overview = session.CaptureHistory( host.ActiveDraft() );
            summary.Text = HistoryPresentation.Summary( overview );
            undo.Text = HistoryPresentation.Target( overview.Undo );
            redo.Text = HistoryPresentation.Target( overview.Redo );
            drafts.ItemsSource = HistoryPresentation.DraftRows( overview );
        }
    }
}
