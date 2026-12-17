using Vipl.BookProof.DocumentNavigation;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly SuppressionScope _applyingChangeNavigation = new();
    private ChangeNavigator? _changeNavigator;

    private ChangeNavigator ChangeNavigation => _changeNavigator ??= new( new ChangeHost( this ), Views, _applyingChangeNavigation, _restoringLocations );

    internal Task SelectedChangeTask => _changeNavigator?.Completion ?? Task.CompletedTask;

    internal Task ChangeShortcutTask { get; private set; } = Task.CompletedTask;

    private void CancelChangeNavigation() => _changeNavigator?.Cancel();

    private void QueueSelectedChange()
    {
        CancelSynchronization();
        UpdateSelectedChangeDetails();
        if ( _liveChange is null || LiveComparison is null || FileWriteInProgress )
            return;
        // A queued layout/caret reveal must not replace explicit review navigation.
        if ( !PdfFocused )
        {
            SuppressBookRevealReads( State.ActiveSide );
        }

        ChangeNavigation.Navigate( _liveChange, _activeText?.IsKeyboardFocusWithin == true );
    }

    private void UpdateSelectedChangeDetails( string? navigation = null )
    {
        UpdatePdfVerificationControls();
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
        label.Text = ChangeEvidenceText.Describe( change, comparison, drafts, verification, verification is null && HasStalePdfVerification(), navigation );
        Describe( label, label.Text );
    }

    private sealed class ChangeHost( StudioWindow window ) : IChangeNavigationHost
    {
        public EditingSession Session => window.Session;

        public TextChange? Focus => window._liveChange;

        public Comparison? Comparison => window.LiveComparison;

        public SyncPanes Active => window.ActiveSyncPane;

        public SyncPanes Visible => window.VisibleSyncPanes;

        public Control Editor => window.EditorHost;

        public int Delay => window.Options.Timing.ChangeNavigationMilliseconds;

        public bool PdfFocused => window.PdfFocused;

        public int PageCount => window._scan.PageCount;

        public IReadOnlyList<PageMarker> Pages => window._liveBaselinePages;

        public SyncPanes PaneFor( BookSide side ) => StudioWindow.PaneFor( side );

        public Task<NavigationMap> MapAsync( CancellationToken ct ) => window.GetNavigationMapAsync( ct );

        public Task RenderPdfAsync() => window.RenderLivePdfAsync();

        public string? Unavailable( DocumentLocation location ) => window.SyncAdapter.Books.Unavailable( location );

        public void Position( DocumentLocation location, CancellationToken glides ) =>
            _ = window.SyncAdapter.Books.PositionSynchronizedBook( Session.Open( location.Side, location.Path ), location, 0, true, glides );

        public void SelectionChanged( DocumentLocation location )
        {
            window.Synchronizer.UseCaret( location.Side );
            if ( window.State.ActiveSide != location.Side || PdfFocused || location.BlockIndex is not { } index )
                return;
            window.StyleSelection = new( location.Side, location.Path, index, Session.Open( location.Side, location.Path ).Revision );
            window.UpdateStyleInspector();
        }

        public void Layout() => window.UpdateLayout();

        public void Report( string message )
        {
            window.UpdateSelectedChangeDetails( message );
            window.UpdateDocumentStatus();
            window.GlobalStatus.Text = message;
        }

        public void Fail( Exception exception )
        {
            var failure = window.OperationFailure( exception, ControlsText.Changes, UiText.ChangeNavigationFailedMessage );
            if ( failure is null )
                return;
            window.GlobalStatus.Text = failure;
            window.UpdateSelectedChangeDetails( failure );
        }
    }
}
