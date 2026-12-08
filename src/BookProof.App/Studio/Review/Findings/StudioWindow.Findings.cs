namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>
    /// The one owner of this window's findings: validation, proofing and the accessibility audit publish their results here,
    /// and the Problems and proofing tables, the Validation ribbon, the counters, navigation and corrections read them back.
    /// </summary>
    private readonly FindingsRegistry _findings = new();

    internal FindingsRegistry Findings => _findings;

    /// <summary>The published result of <paramref name="source"/> for the active session, or null when it has none.</summary>
    private FindingsSnapshot? CurrentFindings( FindingSource source ) => _findings.Current( Session, source );

    /// <summary>Where a correction would start now: the active side, read-only while the PDF has the focus.</summary>
    private FindingTarget CorrectionTarget => new( State.ActiveSide, PdfFocused );

    /// <summary>
    /// Prepares the comparison and the validation of <paramref name="session"/> as one registry run of the validation source.
    /// The run publishes the prepared validation only while it is still the latest; a cancelled, failed or outdated
    /// preparation is recorded as cancelled and leaves the last published result in place.
    /// </summary>
    private async Task<bool> PrepareAnalysisAsync( EditingSession session, bool forceValidation, CancellationToken ct )
    {
        var run = _findings.Begin( FindingSource.Validation, FindingsInput.Of( session ) );
        var prepared = false;
        try
        {
            prepared = await _analysis.PrepareAsync( session.Project, session.ChangeVersion, forceValidation, ct );
        }
        finally
        {
            if ( !prepared )
            {
                _findings.Cancel( run );
            }
        }
        if ( prepared )
        {
            _findings.Publish( FindingsSnapshot.ForValidation( run, _analysis.Validation ) );
        }
        return prepared;
    }

    /// <summary>The registry's validation findings of the active session, in the order the validation reported them.</summary>
    private IEnumerable<ValidationFinding> CurrentValidationFindings() => CurrentFindings( FindingSource.Validation )?.Findings.OfType<ValidationFinding>() ?? [];

    /// <summary>The text that explains a refused correction or ignore of a proofing finding.</summary>
    private static string ProofingRefusalText( FindingRefusal refusal ) => refusal switch
    {
        FindingRefusal.ReadOnly => UiText.ProofingReadOnlyPane,
        FindingRefusal.Resolved => UiText.ProofingFindingResolved,
        FindingRefusal.NotCorrectable => UiText.NoProofingReplacement,
        _ => UiText.ProofingQueueRequiresCheck
    };
}
