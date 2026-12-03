namespace Vipl.BookProof.App.Dialogs.History;

/// <summary>The text the History dialog and the History panel show for one history snapshot.</summary>
internal static class HistoryPresentation
{
    private const int BytesPerMebibyte = 1 << 20;

    internal static string Summary( HistoryOverview overview ) => UiText.Format( UiText.HistoryTransactionSummary, overview.UndoTransactions, overview.RedoTransactions,
        ( double ) overview.Bytes / BytesPerMebibyte, overview.Trimmed );

    internal static string[] DraftRows( HistoryOverview overview ) => [ .. overview.Drafts.Select( draft => UiText.Format( UiText.HistoryDraftRow,
        draft.Path,
        draft.Modified ? draft.SyntaxValid ? UiText.HistoryValidDraft : UiText.HistoryInvalidDraft : UiText.HistoryCleanSource,
        Availability( draft.CanUndo ),
        Availability( draft.CanRedo ) ) ) ];

    internal static string Target( HistoryStep step ) => step.Scope switch
    {
        HistoryScope.Draft => UiText.Format( UiText.HistoryDraftTarget, step.Path ),
        HistoryScope.Revision => UiText.HistoryRevisionTarget,
        HistoryScope.PendingDrafts => UiText.HistoryPendingDrafts,
        _ => UiText.HistoryEmpty
    };

    private static string Availability( bool available ) => available ? UiText.HistoryStepAvailable : UiText.HistoryStepUnavailable;
}
