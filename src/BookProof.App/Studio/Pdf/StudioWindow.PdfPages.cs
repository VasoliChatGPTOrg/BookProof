namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private PdfPagePresenter? _pdfPages;

    private PdfPagePresenter PdfPages => _pdfPages ??= new( new PdfPageHost( this ) );

    internal Task PdfRenderTask => PdfPages.PdfRenderTask;

    private Task RenderLivePdfAsync() => PdfPages.RenderLivePdfAsync();

    /// <summary>
    /// Attaches the scan's input and makes its latest page render and the read of its text layer part of the idle wait
    /// (TD-87, #640): a finished text read retires the navigation map and queues the position status, so work that follows
    /// a scan load must not overlap it.
    /// </summary>
    private void AttachPdfActions()
    {
        WaitWhenIdle( () => PdfRenderTask );
        WaitWhenIdle( () => PdfTextTask );
        PdfPages.AttachPdfInputEvents();
    }

    private void CapturePdfReading() => PdfPages.CapturePdfReading();

    private void RestorePdfReading() => PdfPages.RestorePdfReading();

    private void SetManualPdfZoom( double zoom ) => PdfPages.SetManualPdfZoom( zoom );

    private sealed class PdfPageHost( StudioWindow window ) : IPdfPageHost
    {
        public EditingSession Session => window.Session;

        public LivePdfScan Scan => window._scan;

        public PdfPageCache PdfRenderer => window.PdfRenderer;

        public PdfInspectorPanel Inspector => window._pdfInspection;

        public PdfEvidenceSession? Evidence => window.ScanSession;

        public TextChange? Change => window._liveChange;

        public Comparison? Comparison => window.LiveComparison;

        public bool ComparisonCurrent => window._analysis.IsComparisonCurrent( window.Session.Project );

        public IReadOnlyList<PageMarker> BaselinePages => window._liveBaselinePages;

        public Control Theme => window;

        public int PreviewDpi => window.Options.Pdf.PreviewDpi;

        public bool Closed => window._closed;

        public bool Retired => window._pdfRetired;

        public bool Rendering => window._rendering.Suppressed;

        public bool RestoringLocations => window._restoringLocations.Suppressed;

        public bool Synchronizing => window._synchronizing.Suppressed;

        public bool PdfFocused => window.PdfFocused;

        public SuppressionScope RestoringPdf => window._restoringPdf;

        public LatestOperation DisplayOperation => window._pdfDisplayOperation;

        public WorkerSlots DisplayGate => window._pdfDisplayGate;

        public SyncScrollAnimator Scroll => window._syncScroll;

        public IReadOnlyDictionary<string, List<Control>> Commands => window.Commands;

        public EventWork Events => window.Events;

        public string PdfTitle => UiText.PDF;

        public string OpenTitle => UiText.OpenPDF;

        public Control EmptyPane( string title, string message, Button action ) => window.Panes.Frame( SourcePaneKind.Pdf, PdfSourceCaption, title, DocumentPanes.Placeholder( message, action ) );

        public Control ScanPane( string name, Control content ) => window.Panes.Frame( SourcePaneKind.Pdf, PdfSourceCaption, name, content, role: ControlsText.ReadOnly );

        public void RegisterCleanup( Action cleanup ) => window.Views.Register( cleanup );

        public Button Cmd( string id, string label, string icon ) => window.Cmd( id, label, icon );

        public Button PdfIconButton( string id, string label, string icon ) => window.PdfIconButton( id, label, icon );

        public MenuItem PdfMenuItem( string id, string label, bool check = false ) => window.PdfMenuItem( id, label, check );

        public IDisposable BeginRender( Action cancel ) => window.Work.Begin( WorkKind.RenderingPdf, UiText.WorkRenderingPdf, cancel );

        public void ShowStatus( string message ) => window.GlobalStatus.Text = message;

        public void ReportFailure( Exception failure ) => window.ShowOperationFailure( failure, PdfEvidenceText.PDFSource );

        public void CancelChangeNavigation() => window.CancelChangeNavigation();

        public void ActivatePdfSource() => window.ActivatePdfSource();

        public string? CommandUnavailable( string id ) => window.CommandUnavailable( id );

        public Task<PdfReferenceRegion?> EditRegionAsync( PdfReferenceRegion current, int pages ) => window.Dialogs.PdfRegionAsync( window, current, pages );

        public void UpdateLayout() => window.UpdateLayout();

        public void QueuePositionStatus() => window.PositionIndicator.Queue();

        public void UpdateSelectedChangeDetails() => window.UpdateSelectedChangeDetails();

        public void UpdateDocumentStatus() => window.UpdateDocumentStatus();

        public void UpdateZoomStatus() => window.UpdateZoomStatus();

        public void PdfNavigationChanged() => window.PdfNavigationChanged();

        public PdfAlignmentPanel Alignment => window._pdfAlignment;

        public SyncPanes ActiveSyncPane => window.ActiveSyncPane;

        public int SourceOffset( SourceBuffer buffer, DocumentLocation location ) => window.Linked.ResolveSourceOffset( buffer, location, 0 );

        public void MarkUnsaved() => window.SaveLabel.Text = ShellText.Unsaved;

        public void SelectSyncGroup( SyncPanes panes ) => window.SelectSyncGroup( panes );

        public void CancelSynchronization() => window.CancelSynchronization();

        public void UpdateCommandAvailability( IEnumerable<string> ids, Func<string, string> help ) => window.UpdateCommandAvailability( ids, help );

        public void ReportRenderFailure( Exception failure, string message ) => window.ShowOperationFailure( failure, PdfEvidenceText.PDFSource, message );

        public Task RefreshAfterDraftEditAsync() => window.RefreshAfterDraftEditAsync();
    }
}
