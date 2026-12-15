namespace Vipl.BookProof.App.Dialogs.Validation;

/// <summary>Lists the accessibility findings by severity, rule, resource and evidence; Go to opens the exact element.</summary>
internal sealed class AccessibilityFindingsDialog : FindingNavigationDialog<AccessibilityAuditFinding>
{
    internal AccessibilityFindingsDialog( FindingsSnapshot audit )
        : base( UiText.RibbonAccessibilityAudit, ValidationStatusText.AuditSummary( audit ),
            audit.Findings.IsEmpty && audit.ExcludedDrafts == 0 ? UiText.NoAccessibilityFindings : UiText.AccessibilityAuditLimits,
            Choices( audit ) )
    {
    }

    private static ViewChoice<AccessibilityAuditFinding>[] Choices( FindingsSnapshot audit ) =>
    [
        .. audit.Findings.Cast<AccessibilityAuditFinding>()
            .OrderBy( finding => finding.Audit.Severity )
            .Select( finding => new ViewChoice<AccessibilityAuditFinding>( finding, Caption( finding.Audit ) ) )
    ];

    private static string Caption( AccessibilityFinding finding ) => UiText.Format( UiText.AccessibilityFindingLine,
        finding.Severity == AccessibilitySeverity.Error ? ControlsText.AccessibilityError : ControlsText.AccessibilityWarning,
        UiText.Caption( finding.Rule ),
        finding.Path,
        finding.Evidence );
}
