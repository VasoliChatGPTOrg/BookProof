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

    private sealed class PdfPageHost( StudioWindow window ) : FeatureHost( window ), IPdfPageHost
    {
        public LivePdfScan Scan => Window._scan;

        public PdfPageCache PdfRenderer => Window.PdfRenderer;

        public PdfInspectorPanel Inspector => Window._pdfInspection;

        public PdfEvidenceSession? Evidence => Window.ScanSession;

        public TextChange? Change => Window._liveChange;

        public bool ComparisonCurrent => Window._analysis.IsComparisonCurrent( Window.Session.Project );

        public IReadOnlyList<PageMarker> BaselinePages => Window._liveBaselinePages;

        public Control Theme => Window;

        public int PreviewDpi => Window.Options.Pdf.PreviewDpi;

        public bool Retired => Window._pdfRetired;

        public bool RestoringLocations => Window._restoringLocations.Suppressed;

        public bool Synchronizing => Window._synchronizing.Suppressed;

        public SuppressionScope RestoringPdf => Window._restoringPdf;

        public LatestOperation DisplayOperation => Window._pdfDisplayOperation;

        public WorkerSlots DisplayGate => Window._pdfDisplayGate;

        public SyncScrollAnimator Scroll => Window._syncScroll;

        public string PdfTitle => UiText.PDF;

        public string OpenTitle => UiText.OpenPDF;

        public Control EmptyPane( string title, string message, Button action ) => Window.Panes.Frame( SourcePaneKind.Pdf, PdfSourceCaption, title, DocumentPanes.Placeholder( message, action ) );

        public Control ScanPane( string name, Control content ) => Window.Panes.Frame( SourcePaneKind.Pdf, PdfSourceCaption, name, content, role: ControlsText.ReadOnly );

        public void RegisterCleanup( Action cleanup ) => Window.Views.Register( cleanup );

        public Button Cmd( string id, string label, string icon ) => Window.Cmd( id, label, icon );

        public Button PdfIconButton( string id, string label, string icon ) => Window.PdfIconButton( id, label, icon );

        public MenuItem PdfMenuItem( string id, string label, bool check = false ) => Window.PdfMenuItem( id, label, check );

        public IDisposable BeginRender( Action cancel ) => Window.Work.Begin( WorkKind.RenderingPdf, UiText.WorkRenderingPdf, cancel );

        public void ReportFailure( Exception failure ) => Window.ShowOperationFailure( failure, PdfEvidenceText.PDFSource );

        public void ActivatePdfSource() => Window.ActivatePdfSource();

        public Task<PdfReferenceRegion?> EditRegionAsync( PdfReferenceRegion current, int pages ) => Window.Dialogs.PdfRegionAsync( Window, current, pages );

        public void QueuePositionStatus() => Window.PositionIndicator.Queue();

        public void UpdateSelectedChangeDetails() => Window.UpdateSelectedChangeDetails();

        public void UpdateZoomStatus() => Window.UpdateZoomStatus();

        public void PdfNavigationChanged() => Window.PdfNavigationChanged();

        public PdfAlignmentPanel Alignment => Window._pdfAlignment;

        public SyncPanes ActiveSyncPane => Window.ActiveSyncPane;

        public int SourceOffset( SourceBuffer buffer, DocumentLocation location ) => Window.Linked.ResolveSourceOffset( buffer, location, 0 );

        public void MarkUnsaved() => Window.SaveLabel.Text = ShellText.Unsaved;

        public void SelectSyncGroup( SyncPanes panes ) => Window.SelectSyncGroup( panes );

        public void CancelSynchronization() => Window.CancelSynchronization();

        public void UpdateCommandAvailability( IEnumerable<string> ids, Func<string, string> help ) => Window.UpdateCommandAvailability( ids, help );

        public void ReportRenderFailure( Exception failure, string message ) => Window.ShowOperationFailure( failure, PdfEvidenceText.PDFSource, message );
    }
}
