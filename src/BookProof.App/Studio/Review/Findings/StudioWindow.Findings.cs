using Vipl.BookProof.Proofing.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>
    /// The one owner of this window's findings: validation, proofing and the accessibility audit publish their results here,
    /// and the Problems and proofing tables, the Validation ribbon, the counters, navigation and corrections read them back.
    /// </summary>
    internal FindingsRegistry Findings => _runtime.Findings;

    /// <summary>The published result of <paramref name="source"/> for the active session, or null when it has none.</summary>
    private FindingsSnapshot? CurrentFindings( FindingSource source ) => Findings.Current( Session, source );

    /// <summary>Where a correction would start now: the active side, read-only while the PDF has the focus.</summary>
    private FindingTarget CorrectionTarget => new( State.ActiveSide, PdfFocused );

    /// <summary>The registry's validation findings of the active session, in the order the validation reported them.</summary>
    private IEnumerable<ValidationFinding> CurrentValidationFindings() =>
        CurrentFindings( FindingSource.Validation ) is { Failure: null } result ? result.Findings.OfType<ValidationFinding>() : [];

    /// <summary>The text that explains a refused correction or ignore of a proofing finding.</summary>
    private static string ProofingRefusalText( FindingRefusal refusal ) => refusal switch
    {
        FindingRefusal.ReadOnly => UiText.ProofingReadOnlyPane,
        FindingRefusal.Resolved => UiText.ProofingFindingResolved,
        FindingRefusal.NotCorrectable => ProofingText.NoProofingReplacement,
        _ => ProofingText.ProofingQueueRequiresCheck
    };
}
