using Vipl.BookProof.UI.Diagnostics;

namespace Vipl.BookProof.PdfEvidence;

/// <summary>What the scan's view asks of the window it is shown in: the comparison, the document area, the commands and the status.</summary>
public interface IPdfPageHost
{
    EditingSession Session { get; }
    PdfEvidenceSession? Evidence { get; }
    TextChange? Change { get; }
    Comparison? Comparison { get; }
    bool ComparisonCurrent { get; }
    IReadOnlyList<PageMarker> BaselinePages { get; }
    Control Theme { get; }
    bool Closed { get; }
    bool Writing { get; }
    bool Rendering { get; }
    SuppressionScope Restoring { get; }
    bool Synchronizing { get; }
    SyncScrollAnimator Scroll { get; }
    SyncPanes ActiveSyncPane { get; }
    IReadOnlyDictionary<string, List<Control>> Commands { get; }
    EventWork Events { get; }

    Control EmptyPane( string title, string message, Button action );

    Control ScanPane( string? name, Control content );

    void OnDetach( Action cleanup );

    Button Command( string id, string label, string? icon = null );

    Button ThreeWayCommand();

    MenuItem CommandItem( string id, string label, bool check = false );

    IDisposable BeginRender( Action cancel );

    void ShowStatus( string message );

    void ReportFailure( Exception failure, string operation, string? message );

    string? CommandUnavailable( string id );

    Task<bool> ConfirmRemovalAsync( string? name );

    Task<PdfReferenceRegion?> EditRegionAsync( PdfReferenceRegion current, int pages );

    void CaptureReading();

    void CancelChangeNavigation();

    void ScanActivated();

    void ScanTextRead();

    void UpdateLayout();

    void QueuePositionStatus();

    void UpdateSelectedChangeDetails();

    void UpdateDocumentStatus();

    void UpdateZoomStatus();

    void PdfNavigationChanged();

    int SourceOffset( SourceBuffer buffer, DocumentLocation location );

    void MarkUnsaved();

    void SelectSyncGroup( SyncPanes panes );

    void CancelSynchronization();

    void UpdateCommandAvailability( IEnumerable<string> ids, Func<string, string> help );

    Task RefreshAfterDraftEditAsync();

    Task RefreshAfterStructureChangeAsync();
}
