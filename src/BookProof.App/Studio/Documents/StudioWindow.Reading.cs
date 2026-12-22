namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly SuppressionScope _restoringLocations = new();
    private readonly SuppressionScope _capturingWorkspaceReading = new();

    private ReadingPositions Positions => field ??= new( new ReadingPositionHost( this ) );

    private void CaptureWorkspaceReading() => Positions.CaptureWorkspaceReading();

    private void RestoreWorkspaceReading() => Positions.RestoreWorkspaceReading();

    private void QueueViewportReading( BookSide side, EditorView renderer ) => Positions.QueueViewportReading( side, renderer );

    private void StoreReading( ReadingPosition reading ) => Positions.StoreReading( reading );

    private void SuppressBookRevealReads( BookSide side ) => Positions.SuppressBookRevealReads( side );

    private sealed class ReadingPositionHost( StudioWindow window ) : FeatureHost( window ), IReadingPositionHost
    {
        public SuppressionScope Capturing => Window._capturingWorkspaceReading;

        public bool Restoring => Window._restoringLocations.Suppressed;

        public void CaptureCompanion() => Window.CapturePdfReading();

        public void RestoreCompanion() => Window.RestorePdfReading();

        public void ReadingChanged( BookSide side )
        {
            Window.NavigationChanged( side, true );
            Window.PositionIndicator.Queue();
        }

        public void CapturePanels()
        {
            if ( !Window._restoringToolLayout.Suppressed )
            {
                Window.Arrangement.CaptureToolLayout();
            }

            Window.CaptureToolDockState();
        }
    }

    private async Task SetBookScopeAsync( BookViewScope scope )
    {
        CaptureWorkspaceReading();
        DocumentViewport.ChangeScope( Session, scope, Synchronizer.Reading );
        await RefreshAfterDraftEditAsync();
    }
}
