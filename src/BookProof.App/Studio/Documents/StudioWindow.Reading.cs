namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly SuppressionScope _restoringLocations = new();
    private readonly SuppressionScope _capturingWorkspaceReading = new();

    private ReadingPositions Positions => field ??= new( new ReadingPositionHost( this ) );

    private void CaptureWorkspaceReading() => Positions.CaptureWorkspaceReading();

    private sealed class ReadingPositionHost( StudioWindow window ) : FeatureHost( window ), IReadingPositionHost
    {
        public SuppressionScope Capturing => Window._capturingWorkspaceReading;

        public bool ClicksRead => Window.WordClick is not null || Window.ActiveInkMode is not null;

        public void CaptureCompanion()
        {
            Window.SplitPresenter.Capture();
            Window.PdfPages.CapturePdfReading();
        }

        public void RestoreCompanion()
        {
            Window.SplitPresenter.Restore();
            Window.PdfPages.RestorePdfReading();
        }

        public void SelectParagraph( SourceBuffer buffer, int index ) => Window.SelectParagraph( buffer, index );

        public void ReadingChanged( BookSide side, bool revealed )
        {
            Window.NavigationChanged( side, reading: !revealed, explicitReveal: revealed );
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
