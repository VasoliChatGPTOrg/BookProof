using Avalonia.Automation;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>The History panel's live view of the same snapshot the History dialog shows.</summary>
    private readonly StackPanel _historyPanel = new()
    {
        Name = "StudioHistoryPanel",
        Classes = { "studio-history-panel" }
    };

    private readonly TextBlock _historySummary = StudioControls.Text( string.Empty );
    private readonly TextBlock _historyUndoTarget = StudioControls.Text( string.Empty );
    private readonly TextBlock _historyRedoTarget = StudioControls.Text( string.Empty );
    private readonly ListBox _historyDrafts = new()
    {
        Classes = { "studio-history-drafts" }
    };

    internal StackPanel HistoryPanel => _historyPanel;

    private StackPanel HistoryPanelContent()
    {
        foreach ( var text in new[] { _historySummary, _historyUndoTarget, _historyRedoTarget } )
        {
            text.TextWrapping = TextWrapping.Wrap;
        }

        AutomationProperties.SetName( _historyDrafts, UiText.DraftHistory );
        _historyPanel.Children.AddRange( [ _historySummary,
            Row( Text( UiText.Undo ), _historyUndoTarget ),
            Row( Text( UiText.Redo ), _historyRedoTarget ),
            _historyDrafts,
            Row( Cmd( "undo", UiText.Undo, "undo" ), Cmd( "redo", UiText.Redo, "redo" ), Cmd( "history", UiText.History, "history" ) ) ] );
        return _historyPanel;
    }

    /// <summary>Shows the current history in the panel; edits, undo, redo and draft changes refresh it with the history commands.</summary>
    private void UpdateHistoryPanel()
    {
        if ( Session.Project.After is null )
        {
            _historySummary.Text = UiText.OpenARevisionEPUBFirst;
            _historyUndoTarget.Text = _historyRedoTarget.Text = UiText.HistoryEmpty;
            _historyDrafts.ItemsSource = Array.Empty<string>();
            return;
        }

        var overview = Session.CaptureHistory( ActiveDraftBuffer );
        _historySummary.Text = HistoryPresentation.Summary( overview );
        _historyUndoTarget.Text = HistoryPresentation.Target( overview.Undo );
        _historyRedoTarget.Text = HistoryPresentation.Target( overview.Redo );
        _historyDrafts.ItemsSource = HistoryPresentation.DraftRows( overview );
    }

    private void RegisterHistoryCommands() => _commandRouter.Register( "history", ShowHistoryAsync,
        () => Session.Project.After is null ? UiText.OpenARevisionEPUBFirst : null );

    private async Task ShowHistoryAsync()
    {
        if ( CommandRefused( "history" ) )
            return;
        var session = Session;
        var version = session.ChangeVersion;
        var buffer = ActiveDraftBuffer;
        var choice = await Dialogs.HistoryAsync( this, session.CaptureHistory( buffer ) ).ConfigureAwait(false);
        if ( choice is null )
            return;
        if ( _closed || !ReferenceEquals( Session, session ) || session.ChangeVersion != version || !ReferenceEquals( ActiveDraftBuffer, buffer ) )
        {
            GlobalStatus.Text = UiText.HistoryContextChanged;
            return;
        }
        await UndoOrRedoAsync( choice == HistoryDirection.Redo ).ConfigureAwait(false);
    }
}
