using Vipl.BookProof.DocumentNavigation;
using Vipl.BookProof.Synchronization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private SynchronizationSession? SyncSession => SessionParticipants?.Find<SynchronizationSession>();

    private static SyncPanes PaneFor( BookSide side ) => SyncPlanner.PaneFor( side );

    private SyncControls AlignmentMenu => field ??= new( new SyncControlsHost( this ), UiText.Lookup );

    // The synchronization button of the status bar; the constructor asks through this method for the same reason as
    // it does through DefaultStyleGallery.
    private Button SyncStatusButton() => AlignmentMenu.StatusButton();

    private sealed class SyncControlsHost( StudioWindow window ) : FeatureHost( window ), ISyncControlsHost
    {
        public bool ActionsAttached => Window._actionsAttached;

        public bool UniformComparison => Window.ActiveUniformComparison is not null;

        public bool HasSplit => Window.SplitScrollingUnavailable() is null;

        public string? Detail => Window.SyncFeedback.Detail;

        public string? SyncUnavailable() => Window.SyncUnavailable();

        public void OnDetach( Action cleanup ) => Window.Views.Register( cleanup );

        public Button EditorModeButton( string id, string label ) => Window.EditorModeButton( id, label );
    }

    private SyncPanes ActiveSyncPane => PdfFocused ? SyncPanes.Pdf : PaneFor( State.ActiveSide );

    private SyncPresentation SyncFeedback => field ??= new( () => SyncSession, CancelSynchronization,
        AlignmentMenu.Refresh, UpdateLivePdfControls, _syncScroll.StopAll, message => GlobalStatus.Text = message );

    private void SelectSyncGroup( SyncPanes group ) => SyncFeedback.SelectGroup( group, AlignmentMenu.GroupCaption );

    private SyncPanes VisibleSyncPanes =>
        ( Views[ BookSide.Original ].Host is not null ? SyncPanes.Original : 0 ) | ( Views[ BookSide.Revision ].Host is not null ? SyncPanes.Revision : 0 ) |
        ( State is { Mode: WorkMode.Compare, ThreeWay: true } && _scan.PageCount > 0 ? SyncPanes.Pdf : 0 );

    private string? SyncUnavailable() => SyncSession is { } current
        ? current.Unavailable( ActiveSyncPane, VisibleSyncPanes, UiText.Lookup )
        : UiText.ShowAndLoadAtLeastTwoSelectedSourcesTo;

    // Session: reset by CancelSynchronization.
    private SyncCoordinator? _coordinator;

    private SyncCoordinator Synchronizer => _coordinator ??= new( SyncAdapter, Maps );

    private readonly SyncScrollAnimator _syncScroll = new();
    private readonly SuppressionScope _synchronizing = new();

    private NavigationMapCache? _maps;

    private NavigationMapCache Maps => _maps ??= new( () => Session, () => ScanText.Text, () => _closed );

    internal Task SynchronizationTask => _coordinator?.Completion ?? Task.CompletedTask;

    private void CancelSynchronization()
    {
        _coordinator?.Cancel();
        CancelChangeNavigation();
    }

    private void DisposeSynchronization()
    {
        _coordinator?.Reset();
        CancelChangeNavigation();
        _syncScroll.StopAll();
        PositionIndicator.Cancel();
        RetireNavigationMap();
        ResetUniformMatches();
        Positions.ClearReveals();
        SyncFeedback.Clear();
    }

    private void NavigationChanged( BookSide side, bool reading, bool explicitReveal = false )
    {
        if ( _rendering.Suppressed || _restoringLocations.Suppressed || _capturingWorkspaceReading.Suppressed || _synchronizing.Suppressed || _applyingChangeNavigation.Suppressed || _closed || FileWriteInProgress )
            return;
        Synchronizer.BookMoved( side, reading, explicitReveal,
            reading && ( Positions.Revealing( side ) || !SelectedChangeTask.IsCompleted && _changeNavigator?.IsRunning == true ) );
    }

    private void PdfNavigationChanged()
    {
        if ( _rendering.Suppressed || _restoringLocations.Suppressed || _synchronizing.Suppressed || _closed || FileWriteInProgress )
            return;
        Synchronizer.PdfMoved();
    }

    private Task<NavigationMap> GetNavigationMapAsync( CancellationToken ct, Action? waiting = null ) => Maps.GetAsync( ct, waiting );

    internal Task<NavigationMap>? NavigationMapBuild => _maps?.Build;

    private void RetireNavigationMap() => _maps?.Retire();

    private SyncHost SyncAdapter => field ??= new( this );

    private sealed class SyncHost( StudioWindow window ) : FeatureHost( window ), ISyncHost, ISyncFollowers, ISynchronizedBookHost
    {
        public SyncPanes Active => Window.ActiveSyncPane;

        public SyncPanes Visible => Window.VisibleSyncPanes;

        public int Interval => Window.Options.Timing.SynchronizationMilliseconds;

        internal SynchronizedBooks Books => field ??= new( this, Window.Views, Window._syncScroll, Window._synchronizing, Window._restoringLocations );

        public void UpdateTabs() => Window.UpdateActiveDocumentTabs();

        public void Rebuild( BookSide side ) => Window.RebuildBookPane( side );

        public void StoreReading( ReadingPosition reading ) => Window.StoreReading( reading );

        public int SourceOffset( SourceBuffer buffer, DocumentLocation location ) => Window.Linked.ResolveSourceOffset( buffer, location, 0 );

        public void EndReveal( BookSide side ) => Window.Positions.EndReveal( side );

        public void ActivatePdfSource() => Window.ActivatePdfSource();

        public string? Unavailable() => Window.SyncUnavailable();

        public string Describe( SyncStatus status ) => status switch
        {
            SyncStatus.NoLocation => UiText.NoSemanticLocationInTheActiveDocumentSelectText,
            SyncStatus.InvalidDraft => UiText.ActiveSourceDraftIsInvalidFixItBeforeAligning,
            SyncStatus.Preparing => UiText.SyncPreparing,
            _ => throw new ArgumentOutOfRangeException( nameof( status ) )
        };

        public void Report( string message, bool manual ) => Window.SyncFeedback.ShowResult( message, manual );

        public string? Failure( Exception exception ) => Window.OperationFailure( exception, UiText.SyncScrolling, UiText.SynchronizationFailed );

        public ISyncFollowers Followers => this;

        public string Aligned => UiText.SelectedSourcesAlignedPDFLinkageUsesPageAnchors;

        public string Describe( SyncNotice notice ) => notice switch
        {
            SyncNotice.NoOriginalAnchor => UiText.Format( UiText.SyncNoTargetAnchor, UiText.Caption( BookSide.Original ) ),
            SyncNotice.NoRevisionAnchor => UiText.Format( UiText.SyncNoTargetAnchor, UiText.Caption( BookSide.Revision ) ),
            SyncNotice.PdfTextUnmatched => UiText.SyncPdfTextUnmatched,
            SyncNotice.NoPdfMarker => UiText.SyncNoPdfMarker,
            SyncNotice.NeedsPdfCalibration => UiText.SyncNeedsPdfCalibration,
            _ => throw new ArgumentOutOfRangeException( nameof( notice ) )
        };

        public List<Task> MoveBooks( IReadOnlyList<NavigationTarget> targets, double fraction, bool reading, List<string> messages, CancellationToken ct ) =>
            Books.Apply( targets, fraction, reading, messages, ct );

        public Task MovePdfAsync( int page, bool smooth, CancellationToken ct ) => smooth && Window.PdfPages.Continuous is { } continuous
            ? Window.PdfPages.MoveContinuousPdfAsync( continuous, page, ct )
            : Window.RenderLivePdfAsync();
    }

    private void RegisterSynchronizationCommands()
    {
        WaitWhenIdle( () => SynchronizationTask );
        SessionViews.Add( DisposeSynchronization, CancelSynchronization );
        _commandRouter.Register( "sync",
            () =>
        {
            var sync = Commands[ "sync" ].OfType<Button>().Single( b => b.ContextMenu is not null );
            sync.ContextMenu!.Open( sync );
        } );
        SyncCommands commands = new( SyncFeedback.SelectMode, SelectSyncGroup );
        commands.Register( _commandRouter, () => Synchronizer.Start( true ), SyncUnavailable, () => SyncFeedback.ToggleSmoothing( State ) );
    }
}
