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
        if ( DraftPolicy.HistoryBlocked( Buffers ) is { } blocked )
        {
            throw new InvalidOperationException( blocked );
        }

        if ( !( redo ? CanRedo : CanUndo ) || Project.After is null )
            return;
        var previous = _history.Peek( redo );
        var after = Project.After;
        if ( previous.ReviewFlags.Length > 0 )
        {
            RestoreReviewFlags( previous, after, redo, ct );
            return;
        }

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

    private readonly record struct ReviewFlag( string Fingerprint, bool Reviewed );

    private sealed record Snapshot( BookSnapshot Book, string[] Reviewed )
    {
        internal ImmutableArray<ReviewFlag> ReviewFlags { get; init; } = [];
    }

    private void RestoreReviewFlags( Snapshot previous, Book after, bool redo, CancellationToken ct )
    {
        ct.ThrowIfCancellationRequested();
        var current = Project.Reviewed;
        var inverse = previous.ReviewFlags.Select( flag => new ReviewFlag( flag.Fingerprint, current.Contains( flag.Fingerprint ) ) ).ToImmutableArray();
        _history.Move( Capture( after, ct ) with
        {
            ReviewFlags = inverse
        }, redo );
        foreach ( var flag in previous.ReviewFlags )
        {
            current = flag.Reviewed ? current.Add( flag.Fingerprint ) : current.Remove( flag.Fingerprint );
        }

        if ( !current.SetEquals( Project.Reviewed ) )
        {
            Project.ReplaceReviewed( current );
            Touch();
        }
        else
        {
            Changed?.Invoke( this, EventArgs.Empty );
        }
    }

    /// <summary>Logical UTF-16 decision payloads also consume the retained-history budget.</summary>
    private static long ReviewMetadataBytes( Snapshot snapshot ) => snapshot.Reviewed.Sum( fingerprint => ( long ) fingerprint.Length * sizeof( char ) ) +
        snapshot.ReviewFlags.Sum( flag => ( long ) flag.Fingerprint.Length * sizeof( char ) + sizeof( bool ) );
}
