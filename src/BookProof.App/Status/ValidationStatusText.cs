namespace BookProof.App.Status;

internal sealed record ValidationPresentation( string Detail, string Summary, string Global, bool Stale )
{
    internal string Help => UiText.Format( UiText.ValidationActivationHelp, Detail );
}

internal static class ValidationStatusText
{
    internal static ValidationPresentation Describe( ValidationState state )
    {
        var summary = state.Phase switch
        {
            ValidationPhase.NoRevision => UiText.OpenARevisionToValidateIt,
            ValidationPhase.Failed => UiText.ValidationFailedSummary,
            ValidationPhase.Pending => UiText.ValidationPending,
            ValidationPhase.Drafts => UiText.Format( UiText.ValidationDraftSummary, Counts( state.Check ) ),
            ValidationPhase.Stale => UiText.ValidationStaleSummary,
            _ => Counts( state.Check )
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
        return new( Detail( state ), summary, global, state.IsStale );
    }

    private static string Counts( ValidationCheck check ) => UiText.Format( UiText.ValidationCounts, check.Counts.Errors, check.Counts.Warnings );

    private static string Detail( ValidationState state )
    {
        var detail = state.Phase switch
        {
            ValidationPhase.NoRevision => UiText.NoRevisionValidated,
            ValidationPhase.Failed => UiText.Format( UiText.ValidationFailedDetail, state.Check.Failure ),
            ValidationPhase.Pending => UiText.RevisionNotValidatedYet,
            _ => UiText.Format( UiText.ValidationCommittedDetail,
                state.Check.Original is null ? UiText.CommittedRevision : UiText.CommittedRevisionAudit,
                state.Check.Version,
                state.Check.Counts.Errors,
                state.Check.Counts.Warnings )
        };
        if ( state.Phase == ValidationPhase.Drafts )
        {
            detail += state.InvalidDrafts > 0
                ? UiText.Format( UiText.ValidationInvalidDraftsSuffix, state.PendingDrafts, state.InvalidDrafts )
                : UiText.Format( UiText.ValidationPendingDraftsSuffix, state.PendingDrafts );
        }
        else if ( state.Phase == ValidationPhase.Stale )
        {
            detail += UiText.ValidationStaleSuffix;
        }
        return state.HasRevision ? detail + UiText.InternalValidationSuffix : detail;
    }

    internal static string ProblemCounts( ValidationCheck check, bool hasRevision )
    {
        if ( check.Failure is not null )
            return UiText.ValidationFailedSummary;
        if ( !hasRevision )
            return UiText.NoRevisionValidatedCounts;
        if ( check.Version < 0 )
            return UiText.ValidationPending;
        return UiText.Format( UiText.ValidationProblemCounts, check.Counts.Errors, check.Counts.Warnings, check.Counts.Suggestions );
    }
}
