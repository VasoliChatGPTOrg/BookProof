namespace Vipl.BookProof.Projects;

public enum HistoryScope
{
    None, Draft, Revision, PendingDrafts
}

/// <summary>The next history operation: the active draft goes first, except for a mark of the reader that is newer than its last edit. It never holds mutable book state.</summary>
public sealed record HistoryStep( HistoryScope Scope, string? Path = null )
{
    public bool CanStep => Scope is HistoryScope.Draft or HistoryScope.Revision;
}

public sealed record HistoryOverview( HistoryStep Undo, HistoryStep Redo, int UndoTransactions, int RedoTransactions,
    long Bytes, int Trimmed, ImmutableArray<SourceEditState> Drafts );
