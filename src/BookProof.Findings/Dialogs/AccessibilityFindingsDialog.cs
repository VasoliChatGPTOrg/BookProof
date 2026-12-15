namespace Vipl.BookProof.Findings;

/// <summary>Lists the accessibility findings by severity, rule, resource and evidence; Go to opens the exact element.</summary>
public sealed class AccessibilityFindingsDialog( FindingsSnapshot audit ) : FindingNavigationDialog<AccessibilityAuditFinding>(
    FindingsText.RibbonAccessibilityAudit,
    ValidationStatusText.AuditSummary( audit ),
    audit.Findings.IsEmpty && audit.ExcludedDrafts == 0 ? FindingsText.NoAccessibilityFindings : FindingsText.AccessibilityAuditLimits,
    Choices( audit ) )
{
    private static ViewChoice<AccessibilityAuditFinding>[] Choices( FindingsSnapshot audit ) =>
    [
        .. audit.Findings.Cast<AccessibilityAuditFinding>()
            .OrderBy( finding => finding.Audit.Severity )
            .Select( finding => new ViewChoice<AccessibilityAuditFinding>( finding, Caption( finding.Audit ) ) )
    ];

    private static string Caption( AccessibilityFinding finding ) => ControlsText.Format( FindingsText.AccessibilityFindingLine,
        finding.Severity == AccessibilitySeverity.Error ? ControlsText.AccessibilityError : ControlsText.AccessibilityWarning,
        FindingCaptions.Caption( finding.Rule ),
        finding.Path,
        finding.Evidence );
}
