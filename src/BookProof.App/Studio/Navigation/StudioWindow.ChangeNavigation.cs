using Vipl.BookProof.DocumentNavigation;
using Vipl.BookProof.Synchronization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly SuppressionScope _applyingChangeNavigation = new();

    private ChangeNavigator ChangeNavigation => field ??= _owned.Add( new ChangeNavigator( new ChangeHost( this ), Views, _applyingChangeNavigation, _restoringLocations ) );

    internal Task SelectedChangeTask => ChangeNavigation.Completion;

    private void CancelChangeNavigation() => ChangeNavigation.Cancel();

    private void QueueSelectedChange()
    {
        CancelSynchronization();
        ReviewActions.ShowDetails();
        if ( ReviewActions.Selected is not { } change || LiveComparison is null || FileWriteInProgress )
            return;
        // A queued layout/caret reveal must not replace explicit review navigation.
        if ( !PdfFocused )
        {
            Positions.SuppressBookRevealReads( State.ActiveSide );
        }

        ChangeNavigation.Navigate( change, _activeText?.IsKeyboardFocusWithin == true );
    }

    private sealed class ChangeHost( StudioWindow window ) : FeatureHost( window ), IChangeNavigationHost
    {
        public TextChange? Focus => Window.ReviewActions.Selected;

        public SyncPanes Visible => Window.VisibleSyncPanes;

        public Control Editor => Window.EditorHost;

        public int Delay => Window.Options.Timing.ChangeNavigationMilliseconds;

        public IReadOnlyList<PageMarker> Pages => Window._analysis.OriginalPages;

        public SyncPanes PaneFor( BookSide side ) => SyncPlanner.PaneFor( side );

        public Task<NavigationMap> MapAsync( CancellationToken ct ) => Window.GetNavigationMapAsync( ct );

        public Task RenderPdfAsync() => Window.PdfPages.RenderLivePdfAsync();

        public Task<bool> MarkPassageAsync( ScanPassage? passage, CancellationToken ct ) => Window.PdfPages.MarkPassageAsync( passage, ct );

        public string? Unavailable( DocumentLocation location ) => Window.SyncAdapter.Books.Unavailable( location );

        public void Position( DocumentLocation location, DocumentLocation? row, CancellationToken glides ) =>
            _ = Window.SyncAdapter.Books.PositionSynchronizedBook( Session.Open( location.Side, location.Path ),
                location,
                new()
                {
                    Row = row is { BlockIndex: { } block } ? () => Window.Views[ row.Side ].DesignBlockOffset( row.Path, block, 0 ) : null
                },
                true,
                glides );

        public void SelectionChanged( DocumentLocation location )
        {
            Window.Synchronizer.UseCaret( location.Side );
            if ( Window.State.ActiveSide != location.Side || PdfFocused || location.BlockIndex is not { } index )
                return;
            Window.StyleInspector.StyleSelection = new( location.Side, location.Path, index, Session.Open( location.Side, location.Path ).Revision );
            Window.UpdateStyleInspector();
        }

        void IChangeNavigationHost.Report( string message )
        {
            Window.ReviewActions.ShowDetails( message );
            Window.UpdateDocumentStatus();
            Window.GlobalStatus.Text = message;
        }

        public void Fail( Exception exception )
        {
            var failure = Window.OperationFailure( exception, ControlsText.Changes, UiText.ChangeNavigationFailedMessage );
            if ( failure is null )
                return;
            Window.GlobalStatus.Text = failure;
            Window.ReviewActions.ShowDetails( failure );
        }
    }
}
