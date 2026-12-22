namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private void ShowAccessibilityProblems()
    {
        var result = CurrentFindings( FindingSource.Accessibility );
        _problems.ShowAccessibility( result, result is not null && !Findings.IsCurrent( Session, result ) );
    }
}
