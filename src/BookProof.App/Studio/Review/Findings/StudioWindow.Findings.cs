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

    /// <summary>The registry's validation findings of the active session, in the order the validation reported them.</summary>
    private IEnumerable<ValidationFinding> CurrentValidationFindings() =>
        CurrentFindings( FindingSource.Validation ) is { Failure: null } result ? result.Findings.OfType<ValidationFinding>() : [];
}
