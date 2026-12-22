using System.Runtime.CompilerServices;
using Avalonia.Automation;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using PeachDrawing.PDF;
using Vipl.BookProof.Formatting.Localization;
using Vipl.BookProof.Print;
using Vipl.BookProof.Ribbon.Rendering;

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
