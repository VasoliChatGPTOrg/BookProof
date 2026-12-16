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
            window.PositionIndicator.Queue();
        }

        public void CapturePanels()
        {
            if ( !window._restoringToolLayout.Suppressed )
            {
                window.Arrangement.CaptureToolLayout();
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
                DocumentPanes.RememberDocument( State, side, path );
            }
        }

        State.Scope = scope;
        await RefreshAfterDraftEditAsync();
    }
}
