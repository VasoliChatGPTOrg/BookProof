using Vipl.BookProof.Projects.Localization;

namespace Vipl.BookProof.Projects;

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
        if ( previous.SectionsOnly )
        {
            ct.ThrowIfCancellationRequested();
            _history.Move( Capture( after, ct ) with
            {
                Sections = Project.Sections,
                SectionsOnly = true
            }, redo );
            Project.Sections = previous.Sections!;
            Touch( SessionChangeKind.HistoryChanged );
            return;
        }

        if ( previous.Annotations is { } annotations )
        {
            ct.ThrowIfCancellationRequested();
            _history.Move( CaptureAnnotations( after, ct ) with
            {
                Order = previous.Order
            }, redo );
            Workspace.Annotations = annotations;
            Touch( SessionChangeKind.HistoryChanged );
            return;
        }

        if ( previous.Ink is { } ink )
        {
            ct.ThrowIfCancellationRequested();
            _history.Move( CaptureInk( after, ct ) with
            {
                Order = previous.Order
            }, redo );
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
        var source = previous.Move is { Renames: false } move ? after.GetResourceSource( move.From.Path ) : "";
        var ( staged, content ) = await Task.Run( async () =>
        {
            var restored = await RestoreReviewedHistoryAsync( book, inputs, ct ).ConfigureAwait( false );
            return ( restored, MovedContent.Read( previous.Move, source, restored.Book, ct ) );
        },
            ct );
        ct.ThrowIfCancellationRequested();
        RequireCurrentHistory( revision, version, decisions, previous.PreserveUnselectedDrafts );

        _history.Move( Capture( after, ct ) with
        {
            Sections = previous.Sections is null ? null : Project.Sections,
            PreserveUnselectedDrafts = previous.PreserveUnselectedDrafts,
            Move = previous.Move?.Reversed
        },
            redo );
        var marked = MarkedClosedText();
        Project.ReplaceBook( BookSide.Revision, staged.Book );
        Project.ReplaceReviewed( staged.Reviewed );
        if ( previous.Sections is { } sections )
        {
            Project.Sections = sections;
        }

        FollowContent( content );
        FollowClosedText( marked );
        Touch( SessionChangeKind.HistoryChanged );
        RefreshCleanBuffers();
        ReleaseMissingBuffers();
    }

    private Snapshot Capture( Book book, CancellationToken ct ) => new( BookSnapshot.Capture( book, ct ), [ .. Project.Reviewed ] );

    private bool PreservesDrafts( Snapshot previous ) => previous.SectionsOnly || previous.Annotations is not null || previous.Ink is not null || previous.PreserveUnselectedDrafts && Project.After is { } book &&
        Buffers.Where( buffer => buffer.Modified ).All( buffer => book.FindResource( buffer.Path ) is { IsText: true } &&
            book.GetResourceSource( buffer.Path ) == buffer.Baseline && previous.Book.HasSource( buffer.Path, buffer.Baseline ) );

    private readonly record struct ReviewFlag( string Fingerprint, bool Reviewed );

    private sealed record Snapshot( BookSnapshot Book, string[] Reviewed )
    {

        /// <summary>The feature sections before a change (#606); with SectionsOnly the snapshot restores nothing else.</summary>
        internal ProjectSections? Sections { get; init; }
        internal bool SectionsOnly { get; init; }

        /// <summary>The annotations before an annotation-only change; such a snapshot restores nothing else.</summary>
        internal ImmutableArray<ReadingAnnotation>? Annotations { get; init; }

        /// <summary>The ink before an ink-only change; such a snapshot restores nothing else.</summary>
        internal ImmutableArray<InkStroke>? Ink { get; init; }

        /// <summary>When a change of the annotations or the ink was made; other steps wait for the drafts.</summary>
        internal long Order { get; init; }
        internal ImmutableArray<ReviewFlag> ReviewFlags { get; init; } = [];
        internal bool PreserveUnselectedDrafts { get; init; }

        /// <summary>The way that content which moved between resources goes when this state comes back (#463).</summary>
        internal ResourceMove? Move { get; init; }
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
            throw new BookOperationRefusedException( ProjectsErrors.TheSessionChangedWhileRestoringHistoryYourCurrentWork );
        }
    }

    /// <summary>Logical UTF-16 decision payloads also consume the retained-history budget.</summary>
    private static long ReviewMetadataBytes( Snapshot snapshot ) => ( snapshot.Sections?.HistoryBytes ?? 0 ) +
        ( snapshot.Annotations?.Sum( annotation => ( long ) ( annotation.Excerpt.Length + ( annotation.Note?.Length ?? 0 ) + annotation.Path.Length ) * sizeof( char ) ) ?? 0 ) +
        ( snapshot.Ink is { } ink ? ReadingInk.HistoryBytes( ink ) : 0 ) + snapshot.Reviewed.Sum( fingerprint => ( long ) fingerprint.Length * sizeof( char ) ) +
        snapshot.ReviewFlags.Sum( flag => ( long ) flag.Fingerprint.Length * sizeof( char ) + sizeof( bool ) );
}
