using Vipl.BookProof.UI.Diagnostics;

namespace Vipl.BookProof.PdfEvidence;

/// <summary>Host-owned shell controls, active scan lifetime and integration callbacks for the page presenter.</summary>
public interface IPdfPageHost
{
    EditingSession Session { get; }
    LivePdfScan Scan { get; }
    PdfPageCache PdfRenderer { get; }
    PdfInspectorPanel Inspector { get; }
    PdfEvidenceSession? Evidence { get; }
    TextChange? Change { get; }
    Comparison? Comparison { get; }
    bool ComparisonCurrent { get; }
    IReadOnlyList<PageMarker> BaselinePages { get; }
    Control Theme { get; }
    int PreviewDpi { get; }
    bool Closed { get; }
    bool Retired { get; }
    bool Rendering { get; }
    bool RestoringLocations { get; }
    bool Synchronizing { get; }
    bool PdfFocused { get; }
    SuppressionScope RestoringPdf { get; }
    LatestOperation DisplayOperation { get; }
    WorkerSlots DisplayGate { get; }
    SyncScrollAnimator Scroll { get; }
    IReadOnlyDictionary<string, List<Control>> Commands { get; }
    EventWork Events { get; }
    string PdfTitle { get; }
    string OpenTitle { get; }

    Control EmptyPane( string title, string message, Button action );
    Control ScanPane( string name, Control content );
    void RegisterCleanup( Action cleanup );
    Button Cmd( string id, string label, string icon );
    Button PdfIconButton( string id, string label, string icon );
    MenuItem PdfMenuItem( string id, string label, bool check = false );
    IDisposable BeginRender( Action cancel );
    void ShowStatus( string message );
    void ReportFailure( Exception failure );
    string? CommandUnavailable( string id );
    Task<PdfReferenceRegion?> EditRegionAsync( PdfReferenceRegion current, int pages );
    void CancelChangeNavigation();
    void ActivatePdfSource();
    void UpdateLayout();
    void QueuePositionStatus();
    void UpdateSelectedChangeDetails();
    void UpdateDocumentStatus();
    void UpdateZoomStatus();
    void PdfNavigationChanged();
    void UpdateLivePdfControls();
    Task RefreshAfterDraftEditAsync();
}
