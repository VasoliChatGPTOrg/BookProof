namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>
    /// Why the active finding cannot be corrected or ignored, as the registry's capability says: from the read-only original
    /// or the PDF, for an outdated result, for a finding already resolved, or, for a correction, one without a suggestion.
    /// </summary>
    private string? ProofingActionUnavailable( FindingAction action )
    {
        if ( ActiveProofingIssue is not { } active || CurrentProofingQueue?.Find( active ) is not { } finding )
            return UiText.SelectProofingIssueFirst;
        return Findings.Refusal( Session, finding, CorrectionTarget, action ) is { } refusal ? ProofingRefusalText( refusal ) : null;
    }

    /// <summary>
    /// Corrections and ignores start only from the editable revision: while the read-only original or the PDF is the active
    /// pane they are refused, and going to the finding opens it in the revision.
    /// </summary>
    private string? ProofingCorrectionPaneUnavailable() =>
        FindingCapability.TargetRefusal( CorrectionTarget ) is { } refusal ? ProofingRefusalText( refusal ) : null;

    private void IgnoreProofingOccurrence()
    {
        if ( CommandRefused( ProofingCorrectionCommands.IgnoreOnce ) || CurrentProofingQueue is not { } queue || ActiveProofingIssue is not { } finding )
            return;
        if ( !ProofingChecks.IgnoreOnce( queue, finding ) )
            return;
        ActiveProofing?.SelectFinding( null );
        GlobalStatus.Text = UiText.ProofingOccurrenceIgnored;
        UpdateContentCommands();
    }
}
