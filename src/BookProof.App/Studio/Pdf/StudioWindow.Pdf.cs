using Vipl.BookProof.Workspaces.Compare.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    internal PdfPagePresenter PdfPages => field ??= _owned.Add( new PdfPagePresenter( new PdfPageHost( this ), _names, _runtime.Pdf, _files.Scans.PrepareAsync ) );

    private bool PdfFocused
    {
        get => State.PdfFocused;
        set => State.PdfFocused = value;
    }

    private PdfEvidenceSession? ScanSession => SessionParticipants?.Find<PdfEvidenceSession>();

    private string? PdfUnavailable() => PdfCommands.Unavailable( ScanSession, UiText.Lookup );

    /// <summary>
    /// Attaches the scan's input and makes its latest page render and the read of its text layer part of the idle wait
    /// (TD-87, #640): a finished text read retires the navigation map and queues the position status, so work that follows
    /// a scan load must not overlap it.
    /// </summary>
    private void AttachPdfActions()
    {
        var tabs = _document.Tools;
        tabs.SelectionChanged += ( _, e ) =>
        {
            if ( ReferenceEquals( e.Source, tabs ) && ToolPaneSelected( WorkspaceDockingState.PdfAlignmentPane ) )
            {
                EnsurePdfAlignmentSpace();
            }
        };
        Activity.WaitWhenIdle( () => PdfPages.PdfRenderTask );
        Activity.WaitWhenIdle( () => PdfPages.TextLayer.Pending );
        PdfPages.Attach();
    }

    private void EnsurePdfAlignmentSpace() => EnsureBottomToolSpace( WorkspaceDockingState.PdfAlignmentPane, "Panel.PdfAlignmentMinimumHeight" );

    private sealed class PdfPageHost( StudioWindow window ) : FeatureHost( window ), IPdfPageHost
    {
        public PdfEvidenceSession? Evidence => Window.ScanSession;

        public TextChange? Change => Window.ReviewActions.Selected;

        public bool ComparisonCurrent => Window._analysis.IsComparisonCurrent( Window.Session.Project );

        public IReadOnlyList<PageMarker> BaselinePages => Window._analysis.OriginalPages;

        public Control Theme => Window;

        public bool Synchronizing => Window._synchronizing.Suppressed;

        public SyncScrollAnimator Scroll => Window._syncScroll;

        public Control EmptyPane( string title, string message, Button action ) =>
            Window.Panes.Frame( SourcePaneKind.Pdf, Capitals( UiText.OriginalPDF ), title, DocumentPanes.Placeholder( message, action ) );

        public Control ScanPane( string? name, Control content ) =>
            Window.Panes.Frame( SourcePaneKind.Pdf, Capitals( UiText.OriginalPDF ), name ?? UiText.PDF, content, role: ControlsText.ReadOnly );

        public Button ThreeWayCommand() => Window.Cmd( "three-way", CompareWorkspaceText.Label3Way, "three-way" );

        public MenuItem CommandItem( string id, string label, bool check = false ) => Window.Buttons.CreateItem( id, label, check );

        public IDisposable BeginRender( Action cancel ) => Window.Work.Begin( WorkKind.RenderingPdf, UiText.WorkRenderingPdf, cancel );

        public async Task<bool> ConfirmRemovalAsync( string? name ) =>
            await Window.Choices.RemoveSourceAsync( Window, name ?? UiText.PDF, PdfEvidenceText.RemovePdfConsequence ) == ConfirmationChoice.Discard && !Closed;

        public Task<PdfReferenceRegion?> EditRegionAsync( PdfReferenceRegion current, int pages ) => Window.Dialogs.PdfRegionAsync( Window, current, pages );

        public void ScanActivated()
        {
            Window.UpdateDocumentStatus();
            Window.UpdateEditorContext();
            Window.UpdateStyleInspector();
        }

        public void ScanTextRead()
        {
            Window.Maps.Retire();
            Window.PositionIndicator.Queue();
        }

        public void QueuePositionStatus() => Window.PositionIndicator.Queue();

        public void UpdateSelectedChangeDetails() => Window.ReviewActions.ShowDetails();

        public void UpdateZoomStatus() => Window.UpdateZoomStatus();

        public void PdfNavigationChanged() => Window.PdfNavigationChanged();

        public void MarkUnsaved() => Window.SaveLabel.Text = ShellText.Unsaved;

        public void SelectSyncGroup( SyncPanes panes ) => Window.SelectSyncGroup( panes );

        public void CancelSynchronization() => Window.CancelSynchronization();

        public void UpdateCommandAvailability( IEnumerable<string> ids, Func<string, string> help ) => Window.UpdateCommandAvailability( ids, help );
    }
}
