namespace Vipl.BookProof.App.Status;

internal sealed record ValidationPresentation( string Detail, string Summary, string Global, bool Stale )
{
    internal string Help => UiText.Format( UiText.ValidationActivationHelp, Detail );
}

internal static class ValidationStatusText
{
    internal static string AuditSummary( FindingsSnapshot audit )
    {
        var counts = audit.Counts;
        var summary = UiText.Format( UiText.AccessibilityAuditSummary, counts.Errors, counts.Warnings );
        return audit.ExcludedDrafts == 0 ? summary : $"{summary} {UiText.Format( SourceEditingText.LanguageInventoryExcluded, audit.ExcludedDrafts )}";
    }

    internal static ValidationPresentation Describe( ValidationState state, FindingCounts committedCounts, DraftReview? preview = null )
    {
        var summary = state.Phase switch
        {
            ValidationPhase.NoRevision => UiText.OpenARevisionToValidateIt,
            ValidationPhase.Failed => UiText.ValidationFailedSummary,
            ValidationPhase.Pending => UiText.ValidationPending,
            ValidationPhase.Drafts => UiText.Format( UiText.ValidationDraftSummary, Counts( committedCounts ) ),
            ValidationPhase.Stale => UiText.ValidationStaleSummary,
            _ => Counts( committedCounts )
        };
        var global = state.Phase switch
        {
            ValidationPhase.NoRevision => UiText.ValidationNoRevision,
            ValidationPhase.Failed => UiText.ValidationFailed,
            ValidationPhase.Pending => UiText.ValidationPending,
            ValidationPhase.Drafts => UiText.ValidationDraftsUnvalidated,
            ValidationPhase.Stale => UiText.ValidationStale,
            _ => summary
        };
        var detail = Detail( state, committedCounts );
        if ( state.Phase != ValidationPhase.Drafts || preview is null )
            return new( detail, summary, global, state.IsStale );
        summary = DraftSummary( preview );
        detail += "\n" + summary;
        return new( detail, summary, global, state.IsStale );
    }

    internal static string DraftSummary( DraftReview preview )
    {
        if ( preview.Validation.Failure is { } failure )
            return UiText.Format( UiText.DraftAnalysisFailed, failure );
        return preview.Comparison is { } comparison
            ? UiText.Format( UiText.DraftAnalysisSummary, comparison.Changes.Count, preview.Validation.Counts.Errors, preview.Validation.Counts.Warnings )
            : UiText.Format( UiText.DraftValidationSummary, preview.Validation.Counts.Errors, preview.Validation.Counts.Warnings );
    }

    private static string Counts( FindingCounts counts ) => UiText.Format( UiText.ValidationCounts, counts.Errors, counts.Warnings );

    private static string Detail( ValidationState state, FindingCounts committedCounts )
    {
        var detail = state.Phase switch
        {
            ValidationPhase.NoRevision => UiText.NoRevisionValidated,
            ValidationPhase.Failed => UiText.Format( UiText.ValidationFailedDetail, state.Check.Failure ),
            ValidationPhase.Pending => UiText.RevisionNotValidatedYet,
            _ => UiText.Format( UiText.ValidationCommittedDetail,
                state.Check.AuditsOriginal ? UiText.CommittedRevisionAudit : UiText.CommittedRevision,
                state.Check.Version,
                committedCounts.Errors,
                committedCounts.Warnings )
        };
        detail += state.Phase switch
        {
            ValidationPhase.Drafts when state.InvalidDrafts > 0 => UiText.Format( UiText.ValidationInvalidDraftsSuffix, state.PendingDrafts, state.InvalidDrafts ),
            ValidationPhase.Drafts => UiText.Format( UiText.ValidationPendingDraftsSuffix, state.PendingDrafts ),
            ValidationPhase.Stale => UiText.ValidationStaleSuffix,
            _ => ""
        };
        return state.HasRevision ? detail + UiText.InternalValidationSuffix : detail;
    }

    /// <param name="check">The committed validation, which says whether it failed or is still pending.</param>
    /// <param name="counts">The counts of the registry's validation result that the Problems panel lists.</param>
    /// <param name="hasRevision">Whether a revision is open.</param>
    internal static string ProblemCounts( ValidationCheck check, FindingCounts counts, bool hasRevision )
    {
        if ( check.Failure is not null )
            return UiText.ValidationFailedSummary;
        if ( !hasRevision )
            return UiText.NoRevisionValidatedCounts;
        return check.Version < 0
            ? UiText.ValidationPending
            : UiText.Format( UiText.ValidationProblemCounts, counts.Errors, counts.Warnings, counts.Suggestions );
    }
}
