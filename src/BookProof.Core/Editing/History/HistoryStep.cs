namespace BookProof.Core;

public enum HistoryScope
{
    None, Draft, Revision, PendingDrafts
}

/// <summary>The next history operation under the active-draft-first policy; it never holds mutable book state.</summary>
public sealed record HistoryStep( HistoryScope Scope, string? Path = null )
{
    public bool CanStep => Scope is HistoryScope.Draft or HistoryScope.Revision;
}

public sealed record DraftHistoryStatus( string Path, bool Modified, bool SyntaxValid, bool CanUndo, bool CanRedo );

public sealed record HistoryOverview( HistoryStep Undo, HistoryStep Redo, int UndoTransactions, int RedoTransactions,
    int Retained, long Bytes, int Trimmed, ImmutableArray<DraftHistoryStatus> Drafts );
