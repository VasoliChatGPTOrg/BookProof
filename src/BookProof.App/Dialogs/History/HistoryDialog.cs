namespace BookProof.App.Dialogs.History;

internal enum HistoryDirection
{
    Undo, Redo
}

/// <summary>A read-only snapshot of both history levels; a chosen step is revalidated by the owning window.</summary>
internal sealed class HistoryDialog : StudioDialog
{
    internal HistoryDialog( HistoryOverview overview )
    {
        Classes.Add( "studio-history-dialog" );
        Title = UiText.History;
        const int BytesPerMebibyte = 1 << 20;
        var drafts = Register( "HistoryDrafts",
            new ListBox
            {
                ItemsSource = overview.Drafts.Select( draft => UiText.Format( UiText.HistoryDraftRow,
                    draft.Path,
                    draft.Modified ? draft.SyntaxValid ? UiText.HistoryValidDraft : UiText.HistoryInvalidDraft : UiText.HistoryCleanSource,
                    Availability( draft.CanUndo ),
                    Availability( draft.CanRedo ) ) ).ToArray(),
                Classes = { "studio-history-drafts" }
            },
            UiText.DraftHistory );
        var undo = StepButton( "HistoryUndo", HistoryDirection.Undo, overview.Undo.CanStep );
        var redo = StepButton( "HistoryRedo", HistoryDirection.Redo, overview.Redo.CanStep );
        Content = new StackPanel
        {
            Classes = { "studio-dialog-panel", "studio-dialog-panel-loose" },
            Children =
            {
                DialogTitle( UiText.History ),
                WrappedText( UiText.HistoryPolicyHelp ),
                WrappedText( UiText.Format( UiText.HistoryTransactionSummary, overview.UndoTransactions, overview.RedoTransactions,
                    ( double ) overview.Bytes / BytesPerMebibyte, overview.Trimmed ) ),
                Pair( UiText.Undo, WrappedText( Target( overview.Undo ) ), UiText.Redo, WrappedText( Target( overview.Redo ) ) ),
                drafts,
                StudioControls.Row( CancelButton(), undo, redo )
            }
        };
        SizeToContent = SizeToContent.Height;
    }

    private Button StepButton( string name, HistoryDirection direction, bool enabled )
    {
        var button = Register( name, new Button
        {
            Content = direction == HistoryDirection.Undo ? UiText.Undo : UiText.Redo,
            IsEnabled = enabled
        } );
        button.Click += ( _, _ ) => Close( direction );
        return button;
    }

    private static string Availability( bool available ) => available ? UiText.HistoryStepAvailable : UiText.HistoryStepUnavailable;

    private static string Target( HistoryStep step ) => step.Scope switch
    {
        HistoryScope.Draft => UiText.Format( UiText.HistoryDraftTarget, step.Path ),
        HistoryScope.Revision => UiText.HistoryRevisionTarget,
        HistoryScope.PendingDrafts => UiText.HistoryPendingDrafts,
        _ => UiText.HistoryEmpty
    };
}
