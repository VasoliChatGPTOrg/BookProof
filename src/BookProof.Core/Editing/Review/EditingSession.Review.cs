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

        var context = CaptureReviewContext( ct );
        var inputs = context.Inputs;
        var prepared = await Task.Run( () => PrepareReviewAsync( inputs, change, action, correction ?? "", ct ), ct );
        ct.ThrowIfCancellationRequested();
        if ( !context.IsCurrent( this ) || action != ChangeReviewAction.AcceptRevision && HasDrafts )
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
            CommitRevision( context.Checkpoint, staged );
        }

        return new( prepared.Revision is not null, decisionChanged );
    }

    private static async Task<PreparedReview> PrepareReviewAsync( ReviewBooksSnapshot inputs,
        TextChange requested, ChangeReviewAction action, string correction, CancellationToken ct )
    {
        var fresh = await RestoreReviewComparisonAsync( inputs, ct ).ConfigureAwait( false );
        var targets = fresh.Changes.ToDictionary( change => change.Fingerprint, StringComparer.Ordinal );
        var selected = RequireReviewTarget( targets, requested.Fingerprint );
        var staged = fresh.After.Book;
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
