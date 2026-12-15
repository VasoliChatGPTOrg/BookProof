using Vipl.BookProof.Core;

namespace Vipl.BookProof.Shell.Dialogs;

/// <summary>The text the History dialog and the History panel show for one history snapshot.</summary>
public static class HistoryPresentation
{
    private const int BytesPerMebibyte = 1 << 20;

    public static string Summary( HistoryOverview overview ) => ControlsText.Format( ShellText.HistoryTransactionSummary, overview.UndoTransactions, overview.RedoTransactions,
        ( double ) overview.Bytes / BytesPerMebibyte, overview.Trimmed );

    public static string[] DraftRows( HistoryOverview overview ) => [ .. overview.Drafts.Select( draft => ControlsText.Format( ShellText.HistoryDraftRow,
        draft.Path,
        draft.Modified ? draft.SyntaxValid ? ShellText.HistoryValidDraft : ShellText.HistoryInvalidDraft : ShellText.HistoryCleanSource,
        Availability( draft.CanUndo ),
        Availability( draft.CanRedo ) ) ) ];

    public static string Target( HistoryStep step ) => step.Scope switch
    {
        HistoryScope.Draft => ControlsText.Format( ShellText.HistoryDraftTarget, step.Path ),
        HistoryScope.Revision => ShellText.HistoryRevisionTarget,
        HistoryScope.PendingDrafts => ShellText.HistoryPendingDrafts,
        _ => ShellText.HistoryEmpty
    };

    private static string Availability( bool available ) => available ? ShellText.HistoryStepAvailable : ShellText.HistoryStepUnavailable;
}
