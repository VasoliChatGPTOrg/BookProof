namespace BookProof.Core;

public enum ChangeReviewAction
{
    AcceptRevision, RestoreOriginal, ApplyCorrection
}

public sealed record ChangeReviewResult( bool ContentChanged, bool DecisionChanged );

public sealed partial class EditingSession
{
    private sealed record PreparedReview( TextChange Change, Book? Revision );

    /// <summary>Accept records a decision; Restore and Apply stage one atomic Revision edit against the fresh hunk.</summary>
    public async Task<ChangeReviewResult> ReviewChangeAsync( Comparison comparison, TextChange change, ChangeReviewAction action,
        string? correction = null, CancellationToken ct = default )
    {
        if ( !Enum.IsDefined( action ) )
        {
            throw new ArgumentOutOfRangeException( nameof( action ) );
        }
        if ( action != ChangeReviewAction.AcceptRevision && HasDrafts )
        {
            throw new InvalidOperationException( ErrorText.ApplyOrDiscardSourceDraftsBeforeCorrectingDifferences );
        }

        if ( comparison.Options != Project.Options || !comparison.Changes.Contains( change ) )
        {
            throw new InvalidOperationException( ErrorText.ThisChangeIsStaleCompareAgain );
        }

        var before = Project.Before ?? throw new InvalidOperationException( ErrorText.ReviewNeedsBothBooks );
        var after = Project.After ?? throw new InvalidOperationException( ErrorText.OpenARevisionFirst );
        var version = ChangeVersion;
        var original = BookRevision.Capture( before );
        var revision = BookRevision.Capture( after );
        var options = Project.Options;
        var originalSnapshot = BookSnapshot.Capture( before, ct );
        var snapshot = Capture( after, ct );
        var prepared = await Task.Run( () => PrepareReviewAsync( originalSnapshot, snapshot.Book, options, change, action, correction ?? "", ct ), ct );
        ct.ThrowIfCancellationRequested();
        if ( !original.MatchesCurrent( Project.Before ) || !revision.MatchesCurrent( Project.After ) ||
            version != ChangeVersion || options != Project.Options || action != ChangeReviewAction.AcceptRevision && HasDrafts )
        {
            throw new InvalidOperationException( ErrorText.TheSessionChangedWhileCorrectingTheDifferenceYourCurrent );
        }

        var decisionChanged = action == ChangeReviewAction.AcceptRevision && !Project.Reviewed.Contains( prepared.Change.Fingerprint );
        if ( decisionChanged )
        {
            MarkReviewed( prepared.Change, true );
        }

        if ( prepared.Revision is { } staged )
        {
            CommitRevision( snapshot, staged );
        }

        return new( prepared.Revision is not null, decisionChanged );
    }

    private static async Task<PreparedReview> PrepareReviewAsync( BookSnapshot original, BookSnapshot revision, CompareOptions options,
        TextChange requested, ChangeReviewAction action, string correction, CancellationToken ct )
    {
        var before = await original.RestoreAsync( ct ).ConfigureAwait( false );
        var staged = await revision.RestoreAsync( ct ).ConfigureAwait( false );
        var fresh = ComparisonEngine.Compare( before, staged, options, ct );
        var selected = fresh.Changes.FirstOrDefault( change => change.Fingerprint == requested.Fingerprint )
            ?? throw new InvalidOperationException( ErrorText.ThisChangeIsStaleCompareAgain );
        if ( action == ChangeReviewAction.AcceptRevision )
            return new( selected, null );
        var replacement = action == ChangeReviewAction.RestoreOriginal ? selected.BeforeText : correction;
        if ( replacement == selected.AfterText )
            return new( selected, null );
        TextEditor.Replace( fresh.After, selected.AfterStart, selected.AfterLength, replacement );
        if ( staged.IsEpub )
        {
            foreach ( var document in staged.AllDocuments.Where( document => document.Dirty ) )
            {
                ct.ThrowIfCancellationRequested();
                SourceBuffer.ValidateXhtml( document.Serialize() );
            }
        }

        return new( selected, staged );
    }
}
