namespace Vipl.BookProof.App.Tests;

public sealed partial class ProofingChecks
{
    // Issue #602: show native audit and validation rows together across the supported dock widths and themes.
    internal void CaptureAccessibilityProblems( GuiCaptureReport report )
    {
        var studio = OpenAccessibilityProblems();
        CapturePanelAtWidths( report, studio, "accessibility-problems", studio.UpdateLayout );
    }
}
