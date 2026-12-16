using Vipl.BookProof.ReviewEngine;

namespace Vipl.BookProof.Findings;

public sealed record ValidationPresentation( string Detail, string Summary, string Global, bool Stale )
{
    public string Help => ControlsText.Format( FindingsText.ValidationActivationHelp, Detail );
}

public static class ValidationStatusText
{
    public static string AuditSummary( FindingsSnapshot audit )
    {
        var counts = audit.Counts;
        var summary = ControlsText.Format( FindingsText.AccessibilityAuditSummary, counts.Errors, counts.Warnings );
        return audit.ExcludedDrafts == 0 ? summary : $"{summary} {ControlsText.Format( ControlsText.LanguageInventoryExcluded, audit.ExcludedDrafts )}";
    }

    public static ValidationPresentation Describe( ValidationState state, FindingCounts committedCounts, DraftReview? preview = null )
    {
        var summary = state.Phase switch
        {
            ValidationPhase.NoRevision => FindingsText.OpenARevisionToValidateIt,
            ValidationPhase.Failed => FindingsText.ValidationFailedSummary,
            ValidationPhase.Pending => FindingsText.ValidationPending,
            ValidationPhase.Drafts => ControlsText.Format( FindingsText.ValidationDraftSummary, Counts( committedCounts ) ),
            ValidationPhase.Stale => FindingsText.ValidationStaleSummary,
            _ => Counts( committedCounts )
        };
        var global = state.Phase switch
        {
            ValidationPhase.NoRevision => FindingsText.ValidationNoRevision,
            ValidationPhase.Failed => FindingsText.ValidationFailed,
            ValidationPhase.Pending => FindingsText.ValidationPending,
            ValidationPhase.Drafts => FindingsText.ValidationDraftsUnvalidated,
            ValidationPhase.Stale => FindingsText.ValidationStale,
            _ => summary
        };
        var detail = Detail( state, committedCounts );
        if ( state.Phase != ValidationPhase.Drafts || preview is null )
            return new( detail, summary, global, state.IsStale );
        summary = DraftSummary( preview );
        detail += "\n" + summary;
        return new( detail, summary, global, state.IsStale );
    }

    public static string DraftSummary( DraftReview preview )
    {
        if ( preview.Validation.Failure is { } failure )
            return ControlsText.Format( FindingsText.DraftAnalysisFailed, failure );
        return preview.Comparison is { } comparison
            ? ControlsText.Format( FindingsText.DraftAnalysisSummary, comparison.Changes.Count, preview.Validation.Counts.Errors, preview.Validation.Counts.Warnings )
            : ControlsText.Format( FindingsText.DraftValidationSummary, preview.Validation.Counts.Errors, preview.Validation.Counts.Warnings );
    }

    private static string Counts( FindingCounts counts ) => ControlsText.Format( FindingsText.ValidationCounts, counts.Errors, counts.Warnings );

    private static string Detail( ValidationState state, FindingCounts committedCounts )
    {
        var detail = state.Phase switch
        {
            ValidationPhase.NoRevision => FindingsText.NoRevisionValidated,
            ValidationPhase.Failed => ControlsText.Format( FindingsText.ValidationFailedDetail, state.Check.Failure ),
            ValidationPhase.Pending => FindingsText.RevisionNotValidatedYet,
            _ => ControlsText.Format( FindingsText.ValidationCommittedDetail,
                state.Check.AuditsOriginal ? FindingsText.CommittedRevisionAudit : FindingsText.CommittedRevision,
                state.Check.Version,
                committedCounts.Errors,
                committedCounts.Warnings )
        };
        detail += state.Phase switch
        {
            ValidationPhase.Drafts when state.InvalidDrafts > 0 => ControlsText.Format( FindingsText.ValidationInvalidDraftsSuffix, state.PendingDrafts, state.InvalidDrafts ),
            ValidationPhase.Drafts => ControlsText.Format( FindingsText.ValidationPendingDraftsSuffix, state.PendingDrafts ),
            ValidationPhase.Stale => FindingsText.ValidationStaleSuffix,
            _ => ""
        };
        return state.HasRevision ? detail + FindingsText.InternalValidationSuffix : detail;
    }

    /// <param name="check">The committed validation, which says whether it failed or is still pending.</param>
    /// <param name="counts">The counts of the registry's validation result that the Problems panel lists.</param>
    /// <param name="hasRevision">Whether a revision is open.</param>
    public static string ProblemCounts( ValidationCheck check, FindingCounts counts, bool hasRevision )
    {
        if ( check.Failure is not null )
            return FindingsText.ValidationFailedSummary;
        if ( !hasRevision )
            return FindingsText.NoRevisionValidatedCounts;
        return check.Version < 0
            ? FindingsText.ValidationPending
            : ControlsText.Format( FindingsText.ValidationProblemCounts, counts.Errors, counts.Warnings, counts.Suggestions );
    }
}
