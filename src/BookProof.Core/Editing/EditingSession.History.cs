namespace Vipl.BookProof.Core;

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
        var available = redo ? CanRedo : CanUndo;
        if ( HasDrafts && ( !available || !PreservesDrafts( _history.Peek( redo ) ) ) && DraftPolicy.HistoryBlocked( Buffers ) is { } blocked )
        {
            throw new BookOperationRefusedException( blocked );
        }

        if ( !available || Project.After is null )
            return;
        var previous = _history.Peek( redo );
        var after = Project.After;
        if ( previous.CitationOnly )
        {
            ct.ThrowIfCancellationRequested();
            _history.Move( CaptureCitations( after, ct ), redo );
            Project.ReplaceCitations( previous.Citations! );
            Touch( SessionChangeKind.HistoryChanged );
            return;
        }

        if ( previous.ReferencesOnly )
        {
            ct.ThrowIfCancellationRequested();
            _history.Move( Capture( after, ct ) with
            {
                References = Project.References,
                ReferencesOnly = true
            }, redo );
            Project.ReplaceReferences( previous.References! );
            Touch( SessionChangeKind.HistoryChanged );
            return;
        }

        if ( previous.Annotations is { } annotations )
        {
            ct.ThrowIfCancellationRequested();
            _history.Move( CaptureAnnotations( after, ct ), redo );
            Workspace.Annotations = annotations;
            Touch( SessionChangeKind.HistoryChanged );
            return;
        }

        if ( previous.Ink is { } ink )
        {
            ct.ThrowIfCancellationRequested();
            _history.Move( CaptureInk( after, ct ), redo );
            Workspace.Ink = ink;
            Touch( SessionChangeKind.HistoryChanged );
            return;
        }

        if ( previous.ReviewFlags.Length > 0 )
        {
            await RestoreReviewFlagsAsync( previous, after, redo, ct );
            return;
        }

        var version = ChangeVersion;
        var revision = BookRevision.Capture( after );
        var decisions = CaptureReviewDecisions( ct, previous.Reviewed );
        var inputs = decisions.Inputs;
        var book = previous.Book;
        var staged = await Task.Run( () => RestoreReviewedHistoryAsync( book, inputs, ct ), ct );
        ct.ThrowIfCancellationRequested();
        RequireCurrentHistory( revision, version, decisions, previous.PreserveUnselectedDrafts );

        _history.Move( Capture( after, ct ) with
        {
            Citations = previous.Citations is null ? null : Project.Citations,
            References = previous.References is null ? null : Project.References,
            PreserveUnselectedDrafts = previous.PreserveUnselectedDrafts
        },
            redo );
        Project.ReplaceBook( BookSide.Revision, staged.Book );
        Project.ReplaceReviewed( staged.Reviewed );
        if ( previous.Citations is { } citations )
        {
            Project.ReplaceCitations( citations );
        }
        if ( previous.References is { } references )
        {
            Project.ReplaceReferences( references );
        }

        Touch( SessionChangeKind.HistoryChanged );
        RefreshCleanBuffers();
    }

    private Snapshot Capture( Book book, CancellationToken ct ) => new( BookSnapshot.Capture( book, ct ), [ .. Project.Reviewed ] );

    private bool PreservesDrafts( Snapshot previous ) => previous.CitationOnly || previous.ReferencesOnly || previous.Annotations is not null || previous.Ink is not null || previous.PreserveUnselectedDrafts && Project.After is { } book &&
        Buffers.Where( buffer => buffer.Modified ).All( buffer => book.FindResource( buffer.Path ) is { IsText: true } &&
            book.GetResourceSource( buffer.Path ) == buffer.Baseline && previous.Book.HasSource( buffer.Path, buffer.Baseline ) );

    private readonly record struct ReviewFlag( string Fingerprint, bool Reviewed );

    private sealed record Snapshot( BookSnapshot Book, string[] Reviewed )
    {
        internal CitationLibrary? Citations { get; init; }
        internal bool CitationOnly { get; init; }

        /// <summary>The reference systems before a change (#606); with ReferencesOnly the snapshot restores nothing else.</summary>
        internal ReferenceSystemLibrary? References { get; init; }
        internal bool ReferencesOnly { get; init; }

        /// <summary>The annotations before an annotation-only change; such a snapshot restores nothing else.</summary>
        internal ImmutableArray<ReadingAnnotation>? Annotations { get; init; }

        /// <summary>The ink before an ink-only change; such a snapshot restores nothing else.</summary>
        internal ImmutableArray<InkStroke>? Ink { get; init; }
        internal ImmutableArray<ReviewFlag> ReviewFlags { get; init; } = [];
        internal bool PreserveUnselectedDrafts { get; init; }
    }

    private async Task RestoreReviewFlagsAsync( Snapshot previous, Book after, bool redo, CancellationToken ct )
    {
        ct.ThrowIfCancellationRequested();
        var reviewedBefore = Project.Reviewed;
        var inverse = previous.ReviewFlags.Select( flag => flag with
        {
            Reviewed = reviewedBefore.Contains( flag.Fingerprint )
        } ).ToImmutableArray();
        var current = previous.ReviewFlags.Aggregate( reviewedBefore,
            ( reviewed, flag ) => flag.Reviewed ? reviewed.Add( flag.Fingerprint ) : reviewed.Remove( flag.Fingerprint ) );

        var version = ChangeVersion;
        var revision = BookRevision.Capture( after );
        var decisions = CaptureReviewDecisions( ct, current );
        var inputs = decisions.Inputs;
        var snapshot = Capture( after, ct );
        var book = snapshot.Book;
        var retained = current.Count == 0 ? current : ( await Task.Run( () => RestoreReviewedHistoryAsync( book, inputs, ct ), ct ) ).Reviewed;
        ct.ThrowIfCancellationRequested();
        RequireCurrentHistory( revision, version, decisions );
        _history.Move( snapshot with
        {
            ReviewFlags = inverse
        }, redo );
        if ( !retained.SetEquals( Project.Reviewed ) )
        {
            Project.ReplaceReviewed( retained );
            Touch( SessionChangeKind.HistoryChanged );
        }
        else
        {
            NotifyChange( SessionChangeKind.HistoryChanged );
        }
    }

    private static async Task<PreparedRevision> RestoreReviewedHistoryAsync( BookSnapshot book, ReviewDecisionInputs inputs, CancellationToken ct )
    {
        var restored = await book.RestoreAsync( ct ).ConfigureAwait( false );
        return await inputs.PrepareAsync( restored, ct ).ConfigureAwait( false );
    }

    private void RequireCurrentHistory( BookRevision revision, long version, ReviewDecisionContext decisions, bool preservesDrafts = false )
    {
        if ( !revision.MatchesCurrent( Project.After ) || !decisions.IsCurrent( Project ) || version != ChangeVersion || !preservesDrafts && HasDrafts )
        {
            throw new BookOperationRefusedException( ErrorText.TheSessionChangedWhileRestoringHistoryYourCurrentWork );
        }
    }

    /// <summary>Logical UTF-16 decision payloads also consume the retained-history budget.</summary>
    private static long ReviewMetadataBytes( Snapshot snapshot ) => ( snapshot.Citations?.HistoryBytes ?? 0 ) + ( snapshot.References?.HistoryBytes ?? 0 ) +
        ( snapshot.Annotations?.Sum( annotation => ( long ) ( annotation.Excerpt.Length + ( annotation.Note?.Length ?? 0 ) + annotation.Path.Length ) * sizeof( char ) ) ?? 0 ) +
        ( snapshot.Ink is { } ink ? ReadingInk.HistoryBytes( ink ) : 0 ) + snapshot.Reviewed.Sum( fingerprint => ( long ) fingerprint.Length * sizeof( char ) ) +
        snapshot.ReviewFlags.Sum( flag => ( long ) flag.Fingerprint.Length * sizeof( char ) + sizeof( bool ) );
}
