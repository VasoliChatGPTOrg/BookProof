namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly SuppressionScope _restoringLocations = new();
    private bool _focusRestoredDocument;
    private readonly SuppressionScope _capturingWorkspaceReading = new();

    private ReadingPositions Positions => field ??= new( new ReadingPositionHost( this ) );

    private void CaptureWorkspaceReading() => Positions.CaptureWorkspaceReading();
    private void RestoreWorkspaceReading() => Positions.RestoreWorkspaceReading();
    private void QueueViewportReading( BookSide side, EditorView renderer ) => Positions.QueueViewportReading( side, renderer );
    private void StoreReading( ReadingPosition reading ) => Positions.StoreReading( reading );
    private void SuppressBookRevealReads( BookSide side ) => Positions.SuppressBookRevealReads( side );

    private sealed class ReadingPositionHost( StudioWindow window ) : IReadingPositionHost
    {
        public EditingSession Session => window.Session;
        public DocumentViews Views => window.Views;
        public LinkedEditors Linked => window.Linked;
        public SuppressionScope Capturing => window._capturingWorkspaceReading;
        public bool Restoring => window._restoringLocations.Suppressed;
        public bool Rendering => window._rendering.Suppressed;
        public bool PdfFocused => window.PdfFocused;
        public bool Closed => window._closed;
        public bool FocusDocument => window._focusRestoredDocument;

        public void UpdateLayout() => window.UpdateLayout();
        public void CaptureCompanion() => window.CapturePdfReading();
        public void RestoreCompanion() => window.RestorePdfReading();

        public void ReadingChanged( BookSide side )
        {
            window.NavigationChanged( side, true );
            window.QueuePositionStatus();
        }

        public void CapturePanels()
        {
            if ( !window._restoringToolLayout.Suppressed )
            {
                window.CaptureToolLayout();
            }

            window.CaptureToolDockState();
        }
    }

    private async Task SetBookScopeAsync( BookViewScope scope )
    {
        CaptureWorkspaceReading();
        if ( scope == BookViewScope.CurrentHtml )
        {
            foreach ( var ( side, path ) in State.ReadingResources )
            {
                if ( !_syncReading.GetValueOrDefault( side ) || Session.BookFor( side ) is not { } book || !WorkspaceState.IsTextResource( book, path ) )
                    continue;
                RememberSideDocument( side, path );
            }
        }

        State.Scope = scope;
        await RefreshAfterDraftEditAsync();
    }

    private void CapturePdfReading()
    {
        if ( _livePdfContinuous is { } continuous )
        {
            if ( !_rendering.Suppressed && !_restoringLocations.Suppressed && !_restoringPdf.Suppressed )
            {
                CaptureContinuousPdfReading( continuous );
            }

            return;
        }

        if ( _rendering.Suppressed || _restoringLocations.Suppressed || _restoringPdf.Suppressed || _scan.Rendering || _scan.RenderError is not null || _livePdfViewport is null || _livePdfImage is null || !double.IsFinite( _livePdfImage.Width ) || !double.IsFinite( _livePdfImage.Height ) || _livePdfImage.Width <= 0 || _livePdfImage.Height <= 0 )
            return;
        var view = State.PdfView;
        view.Page = Session.Project.PdfPage;
        view.ViewportX = Math.Clamp( _livePdfViewport.Offset.X / _livePdfImage.Width, 0, 1 );
        view.ViewportY = Math.Clamp( _livePdfViewport.Offset.Y / _livePdfImage.Height, 0, 1 );
    }

    private void RestorePdfReading()
    {
        if ( _livePdfContinuous is { } continuous )
        {
            continuous.ScrollToPage( Session.Project.PdfPage, State.PdfView.Page == Session.Project.PdfPage ? State.PdfView.ViewportY : 0 );
            return;
        }

        if ( _livePdfViewport is not null && _livePdfImage is not null && double.IsFinite( _livePdfImage.Width ) && double.IsFinite( _livePdfImage.Height ) && State.PdfView.Page == Session.Project.PdfPage )
        {
            _livePdfViewport.Offset = new( State.PdfView.ViewportX * Math.Max( 0, _livePdfImage.Width ), State.PdfView.ViewportY * Math.Max( 0, _livePdfImage.Height ) );
        }
    }
}
