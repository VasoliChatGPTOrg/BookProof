namespace BookProof.Core;

/// <summary>Undo and redo of revision transactions through bounded book snapshots.</summary>
public sealed partial class EditingSession
{
    public bool CanUndo => _history.CanUndo;

    public bool CanRedo => _history.CanRedo;

    public long HistoryBytes => _history.Bytes;

    public int HistoryCount => _history.Count;

    public int TrimmedHistoryCount => _history.Dropped;

    public async Task UndoAsync( CancellationToken ct = default ) => await RestoreAsync( false, ct );

    public async Task RedoAsync( CancellationToken ct = default ) => await RestoreAsync( true, ct );

    private async Task RestoreAsync( bool redo, CancellationToken ct )
    {
        if ( HasDrafts )
        {
            throw new InvalidOperationException( ErrorText.ApplyOrDiscardDraftsBeforeUndoRedo );
        }

        if ( !( redo ? CanRedo : CanUndo ) || Project.After is null )
            return;
        var previous = _history.Peek( redo );
        var after = Project.After;
        var version = ChangeVersion;
        var revision = BookRevision.Capture( after );
        var staged = await previous.Book.RestoreAsync( ct );
        ct.ThrowIfCancellationRequested();
        if ( !revision.MatchesCurrent( Project.After ) || version != ChangeVersion || HasDrafts )
        {
            throw new InvalidOperationException( ErrorText.TheSessionChangedWhileRestoringHistoryYourCurrentWork );
        }

        _history.Move( Capture( after, ct ), redo );
        Project.ReplaceBook( BookSide.Revision, staged );
        Project.ReplaceReviewed( previous.Reviewed );
        Touch();
        RefreshCleanBuffers();
    }

    private Snapshot Capture( Book book, CancellationToken ct ) => new( BookSnapshot.Capture( book, ct ), [ .. Project.Reviewed ] );

    private sealed record Snapshot( BookSnapshot Book, string[] Reviewed );
}
