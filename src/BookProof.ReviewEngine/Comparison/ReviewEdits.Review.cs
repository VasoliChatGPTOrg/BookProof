using Vipl.BookProof.ReviewEngine.Localization;

namespace Vipl.BookProof.ReviewEngine;

public enum ChangeReviewAction
{
    AcceptRevision, RestoreOriginal, ApplyCorrection
}

public sealed record ChangeReviewResult( bool ContentChanged, bool DecisionChanged );

public static partial class ReviewEdits
{
    /// <summary>
    /// Accept records a decision and leaves drafts alone. Restore and Apply are Revision transactions under the draft policy:
    /// valid pending drafts commit with the correction in one step, and the hunk is found again after them, so a hunk the
    /// drafts changed is refused as stale with nothing committed.
    /// </summary>
    public static async Task<ChangeReviewResult> ReviewChangeAsync( this EditingSession session, Comparison comparison, TextChange change, ChangeReviewAction action,
        string? correction = null, CancellationToken ct = default )
    {
        if ( !Enum.IsDefined( action ) )
        {
            throw new ArgumentOutOfRangeException( nameof( action ) );
        }

        if ( comparison.Options != session.Project.Options || !comparison.Changes.Contains( change ) )
        {
            throw new BookOperationRefusedException( ReviewEngineErrors.ThisChangeIsStaleCompareAgain );
        }

        if ( action == ChangeReviewAction.AcceptRevision )
            return await AcceptChangeAsync( session, change, ct );
        var replacement = action == ChangeReviewAction.RestoreOriginal ? change.BeforeText : correction ?? "";
        var drafted = session.HasDrafts;
        if ( replacement == change.AfterText && !drafted )
            return new( false, false );
        return new( await CorrectChangeAsync( session, change.Fingerprint, action, correction ?? "", ct ) || drafted, false );
    }

    private static async Task<ChangeReviewResult> AcceptChangeAsync( EditingSession session, TextChange change, CancellationToken ct )
    {
        var context = CaptureReviewContext( session, ct );
        var inputs = context.Inputs;
        var target = await Task.Run( () => FindReviewTargetAsync( inputs, change.Fingerprint, ct ), ct );
        ct.ThrowIfCancellationRequested();
        if ( !context.IsCurrent( session ) )
        {
            throw new BookOperationRefusedException( ReviewEngineErrors.TheSessionChangedWhileCorrectingTheDifferenceYourCurrent );
        }

        var decisionChanged = !session.Project.Reviewed.Contains( target.Fingerprint );
        if ( decisionChanged )
        {
            session.MarkReviewed( target, true );
        }

        return new( false, decisionChanged );
    }

    /// <summary>Replaces the fresh hunk in the staged Revision, after any pending drafts, and reports whether its text changed.</summary>
    private static async Task<bool> CorrectChangeAsync( EditingSession session, string fingerprint, ChangeReviewAction action, string correction, CancellationToken ct )
    {
        var original = BookSnapshot.Capture( session.Project.Before ?? throw new BookOperationRefusedException( ReviewEngineErrors.ReviewNeedsBothBooks ), ct );
        var options = session.Project.Options;
        var changed = false;
        await session.EditRevisionAsync( async ( staged, token ) =>
        {
            var before = await original.RestoreAsync( token ).ConfigureAwait( false );
            var fresh = ComparisonEngine.Compare( before, staged, options, token );
            var selected = RequireReviewTarget( fresh.Changes.ToDictionary( entry => entry.Fingerprint, StringComparer.Ordinal ), fingerprint );
            var replacement = action == ChangeReviewAction.RestoreOriginal ? selected.BeforeText : correction;
            if ( replacement == selected.AfterText )
                return;
            TextEditor.Replace( fresh.After, selected.AfterStart, selected.AfterLength, replacement, options.Granularity );
            changed = true;
        },
            ReviewEngineErrors.TheSessionChangedWhileCorrectingTheDifferenceYourCurrent,
            ct ).ConfigureAwait( false );
        return changed;
    }

    /// <summary>The selected hunk as a fresh comparison of the captured books finds it, or a stale refusal.</summary>
    private static async Task<TextChange> FindReviewTargetAsync( ReviewBooksSnapshot inputs, string fingerprint, CancellationToken ct )
    {
        var fresh = await RestoreReviewComparisonAsync( inputs, ct ).ConfigureAwait( false );
        return RequireReviewTarget( fresh.Changes.ToDictionary( change => change.Fingerprint, StringComparer.Ordinal ), fingerprint );
    }
}
