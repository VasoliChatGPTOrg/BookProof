using Avalonia;
using Avalonia.Headless;
using Vipl.BookProof.PdfEvidence.Tests;
using Vipl.BookProof.UI.Themes;

[ assembly: AvaloniaTestApplication( typeof( ScanTestApplication ) ) ]

namespace Vipl.BookProof.PdfEvidence.Tests;

/// <summary>The headless application of this package's checks: real Skia, so they read the pixels of a page, and the layout metrics of its views (#581, #657).</summary>
public sealed class ScanTestApplication : Application
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<ScanTestApplication>().WithInterFont().UseHeadless( new()
    {
        UseHeadlessDrawing = false
    } ).UseSkia();

    public override void Initialize()
    {
        Styles.Add( new StudioMetrics() );
        Styles.Add( new PdfEvidenceModule().CreateStyles() );
    }
}
