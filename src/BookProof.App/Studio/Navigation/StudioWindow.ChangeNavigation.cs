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
        UpdateSelectedChangeDetails();
        if ( _liveChange is null || LiveComparison is null || FileWriteInProgress )
            return;
        // A queued layout/caret reveal must not replace explicit review navigation.
        if ( !PdfFocused )
        {
            Positions.SuppressBookRevealReads( State.ActiveSide );
        }

        ChangeNavigation.Navigate( _liveChange, _activeText?.IsKeyboardFocusWithin == true );
    }

    private void UpdateSelectedChangeDetails( string? navigation = null )
    {
        PdfPages.UpdatePdfVerificationControls();
        var label = _inspector.ChangeDetails;
        var change = _liveChange;
        var comparison = LiveComparison;
        if ( change is null || comparison is null )
        {
            label.Text = ShellText.NoSelectedChange;
            return;
        }

        var drafts = Session.Buffers.Any( buffer => buffer is { Side: BookSide.Revision, Modified: true } );
        var verification = CurrentPdfVerification();
        label.Text = ChangeEvidenceText.Describe( change, comparison, drafts, verification, verification is null && PdfPages.HasStalePdfVerification(), navigation );
        Describe( label, label.Text );
    }

    private sealed class ChangeHost( StudioWindow window ) : FeatureHost( window ), IChangeNavigationHost
    {
        public TextChange? Focus => Window._liveChange;

        public SyncPanes Active => Window.ActiveSyncPane;

        public SyncPanes Visible => Window.VisibleSyncPanes;

        public Control Editor => Window.EditorHost;

        public int Delay => Window.Options.Timing.ChangeNavigationMilliseconds;

        public IReadOnlyList<PageMarker> Pages => Window._liveBaselinePages;

        public SyncPanes PaneFor( BookSide side ) => SyncPlanner.PaneFor( side );

        public Task<NavigationMap> MapAsync( CancellationToken ct ) => Window.GetNavigationMapAsync( ct );

        public Task RenderPdfAsync() => Window.RenderLivePdfAsync();

        public string? Unavailable( DocumentLocation location ) => Window.SyncAdapter.Books.Unavailable( location );

        public void Position( DocumentLocation location, CancellationToken glides ) =>
            _ = Window.SyncAdapter.Books.PositionSynchronizedBook( Session.Open( location.Side, location.Path ), location, 0, true, glides );

        public void SelectionChanged( DocumentLocation location )
        {
            Window.Synchronizer.UseCaret( location.Side );
            if ( Window.State.ActiveSide != location.Side || PdfFocused || location.BlockIndex is not { } index )
                return;
            Window.StyleInspector.StyleSelection = new( location.Side, location.Path, index, Session.Open( location.Side, location.Path ).Revision );
            Window.UpdateStyleInspector();
        }

        public void Layout() => Window.UpdateLayout();

        void IChangeNavigationHost.Report( string message )
        {
            Window.UpdateSelectedChangeDetails( message );
            Window.UpdateDocumentStatus();
            Window.GlobalStatus.Text = message;
        }

        public void Fail( Exception exception )
        {
            var failure = Window.OperationFailure( exception, ControlsText.Changes, UiText.ChangeNavigationFailedMessage );
            if ( failure is null )
                return;
            Window.GlobalStatus.Text = failure;
            Window.UpdateSelectedChangeDetails( failure );
        }
    }
}
