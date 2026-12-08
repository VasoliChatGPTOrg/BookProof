namespace Vipl.BookProof.App.Dialogs.Validation;

/// <summary>Lists the accessibility findings by severity, rule, resource and evidence; Go to opens the exact element.</summary>
internal sealed class AccessibilityFindingsDialog : FindingNavigationDialog<AccessibilityFinding>
{
    internal AccessibilityFindingsDialog( IReadOnlyList<AccessibilityFinding> findings )
        : base( UiText.RibbonAccessibilityAudit,
            UiText.Format( UiText.AccessibilityAuditSummary, findings.Count( finding => finding.Severity == AccessibilitySeverity.Error ),
                findings.Count( finding => finding.Severity == AccessibilitySeverity.Warning ) ),
            findings.Count == 0 ? UiText.NoAccessibilityFindings : UiText.AccessibilityAuditLimits,
            [ .. findings.OrderBy( finding => finding.Severity ).Select( finding => new ViewChoice<AccessibilityFinding>( finding, Caption( finding ) ) ) ] )
    {
    }

    private static string Caption( AccessibilityFinding finding ) => UiText.Format( UiText.AccessibilityFindingLine,
        finding.Severity == AccessibilitySeverity.Error ? UiText.AccessibilityError : UiText.AccessibilityWarning,
        UiText.Caption( finding.Rule ),
        finding.Path,
        finding.Evidence );
}
