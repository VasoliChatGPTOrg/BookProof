using Vipl.BookProof.DocumentNavigation;
using Vipl.BookProof.Synchronization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private SynchronizationSession? SyncSession => _sessionScope?.Find<SynchronizationSession>();

    private static string DescribeNotice( SyncNotice notice ) => notice switch
    {
        SyncNotice.NoOriginalAnchor => UiText.Format( UiText.SyncNoTargetAnchor, UiText.Caption( BookSide.Original ) ),
        SyncNotice.NoRevisionAnchor => UiText.Format( UiText.SyncNoTargetAnchor, UiText.Caption( BookSide.Revision ) ),
        SyncNotice.PdfTextUnmatched => UiText.SyncPdfTextUnmatched,
        SyncNotice.NoPdfMarker => UiText.SyncNoPdfMarker,
        SyncNotice.NeedsPdfCalibration => UiText.SyncNeedsPdfCalibration,
        _ => throw new ArgumentOutOfRangeException( nameof( notice ) )
    };

    private static SyncPanes PaneFor( BookSide side ) => SyncPlanner.PaneFor( side );

    private SyncControls AlignmentMenu => field ??= new( new SyncControlsHost( this ), UiText.Lookup );

    private sealed class SyncControlsHost( StudioWindow window ) : ISyncControlsHost
    {
        public WorkspaceState State => window.State;
        public IReadOnlyDictionary<string, List<Control>> Commands => window.Commands;
        public bool ActionsAttached => window._actionsAttached;
        public bool UniformComparison => window.ActiveUniformComparison is not null;
        public bool HasSplit => window.SplitScrollingUnavailable() is null;
        public string? Detail => window._syncDetail;

        public string? SyncUnavailable() => window.SyncUnavailable();

        public string? CommandUnavailable( string id ) => window.CommandUnavailable( id );

        public void Track( string id, Control control ) => window.Track( id, control );

        public void StartCommand( string id ) => window.StartCommand( id );

        public void OnDetach( Action cleanup ) => window.Views.Register( cleanup );

        public Button EditorModeButton( string id, string label ) => window.EditorModeButton( id, label );
    }

    private SyncPanes ActiveSyncPane => PdfFocused ? SyncPanes.Pdf : PaneFor( State.ActiveSide );

    private void SelectSyncGroup( SyncPanes group )
    {
        CancelSynchronization();
        SyncSession?.SelectGroup( group );
        AlignmentMenu.Refresh();
        UpdateLivePdfControls();
        GlobalStatus.Text = UiText.Format( UiText.SyncGroupExcludedPanesRemainIndependent, AlignmentMenu.GroupCaption( group ) );
    }

    private void ToggleSmoothSync()
    {
        SyncSession?.ToggleSmoothing();
        if ( !State.SmoothSync )
        {
            _syncScroll.StopAll();
        }

        AlignmentMenu.Refresh();
        GlobalStatus.Text = State.SmoothSync ? UiText.SmoothSyncOn : UiText.SmoothSyncOff;
    }

    private void SetSyncMode( SynchronizationMode mode )
    {
        CancelSynchronization();
        SyncSession?.SelectMode( mode );
        _syncDetail = mode == SynchronizationMode.Locked ? UiText.SyncAutomaticNavigation : UiText.SyncIndependentPositions;
        AlignmentMenu.Refresh();
        GlobalStatus.Text = UiText.Format( UiText.Sync2, SyncControls.SyncModeCaption( mode ), _syncDetail );
    }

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

    private string? _syncDetail;
    private readonly Dictionary<BookSide, bool> _syncReading = [];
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
        CancelSynchronization();
        _syncScroll.StopAll();
        PositionIndicator.Cancel();
        RetireNavigationMap();
        ResetUniformMatches();
        _syncReading.Clear();
        Positions.ClearReveals();
        _syncDetail = null;
    }

    private void NavigationChanged( BookSide side, bool reading, bool explicitReveal = false )
    {
        if ( _rendering.Suppressed || _restoringLocations.Suppressed || _capturingWorkspaceReading.Suppressed || _synchronizing.Suppressed || _applyingChangeNavigation.Suppressed || _closed || FileWriteInProgress || ActiveSyncPane != PaneFor( side ) )
            return;
        switch ( reading )
        {
            case false when !explicitReveal:
                Positions.EndReveal( side );
                break;
            case true when Positions.Revealing( side ):
            // Reflow/caret visibility can emit scroll events while an explicit change is loading.
            // Actual pointer input cancels that navigation at the source pane boundary instead.
            case true when !SelectedChangeTask.IsCompleted && _changeNavigator?.IsRunning == true:
                return;
        }
        CancelChangeNavigation();
        _syncReading[ side ] = reading;
        SynchronizeIfLocked();
    }

    private void PdfNavigationChanged()
    {
        if ( _rendering.Suppressed || _restoringLocations.Suppressed || _synchronizing.Suppressed || _closed || FileWriteInProgress )
            return;
        CancelChangeNavigation();
        ActivatePdfSource();
        SynchronizeIfLocked();
    }

    private void SynchronizeIfLocked()
    {
        if ( Synchronizer.ShouldFollow )
        {
            StartSynchronization( false );
        }
    }

    private Task StartSynchronization( bool manual )
    {
        CancelChangeNavigation();
        return Synchronizer.Start( manual );
    }

    private Task<NavigationMap> GetNavigationMapAsync( CancellationToken ct, Action? waiting = null ) => Maps.GetAsync( ct, waiting );

    internal Task<NavigationMap>? NavigationMapBuild => _maps?.Build;

    private void RetireNavigationMap() => _maps?.Retire();

    private SyncHost SyncAdapter => field ??= new( this );

    private sealed class SyncHost( StudioWindow window ) : ISyncHost, ISynchronizedBookHost
    {
        public EditingSession Session => window.Session;
        public SyncPanes Active => window.ActiveSyncPane;
        public SyncPanes Visible => window.VisibleSyncPanes;
        public int PageCount => window._scan.PageCount;
        public int Interval => window.Options.Timing.SynchronizationMilliseconds;

        internal SynchronizedBooks Books => field ??= new( this, window.Views, window._syncScroll, window._synchronizing, window._restoringLocations );

        public bool PdfFocused => window.PdfFocused;

        public void UpdateLayout() => window.UpdateLayout();

        public void UpdateTabs() => window.UpdateActiveDocumentTabs();

        public void Rebuild( BookSide side ) => window.RebuildBookPane( side );

        public void StoreReading( ReadingPosition reading ) => window.StoreReading( reading );

        public int SourceOffset( SourceBuffer buffer, DocumentLocation location ) => window.Linked.ResolveSourceOffset( buffer, location, 0 );

        public bool Reading( BookSide side ) => window._syncReading.GetValueOrDefault( side );

        public string? Unavailable() => window.SyncUnavailable();

        public ( DocumentLocation? Location, double Fraction ) Position( BookSide side, string? path, bool reading ) =>
            PositionStatusPresenter.PositionFor( window.State, side, path, reading );

        public string Describe( SyncStatus status ) => status switch
        {
            SyncStatus.NoLocation => UiText.NoSemanticLocationInTheActiveDocumentSelectText,
            SyncStatus.InvalidDraft => UiText.ActiveSourceDraftIsInvalidFixItBeforeAligning,
            SyncStatus.Preparing => UiText.SyncPreparing,
            _ => throw new ArgumentOutOfRangeException( nameof( status ) )
        };

        public void Report( string message, bool manual ) => window.SetSyncResult( message, manual );

        public string? Failure( Exception exception ) => window.OperationFailure( exception, UiText.SyncScrolling, UiText.SynchronizationFailed );

        public async Task<string> ApplyAsync( SyncPlan plan, double fraction, bool reading, CancellationToken ct )
        {
            var messages = plan.Messages.Select( DescribeNotice ).ToList();
            var motions = Books.Apply( plan.Targets, fraction, reading, messages, ct );
            if ( plan.PdfPage is { } page && page != Session.Project.PdfPage )
            {
                Session.ShowPdfPage( page );
                if ( Session.Workspace.SmoothSync && window.PdfPages.Continuous is { } continuous )
                {
                    motions.Add( window.PdfPages.MoveContinuousPdfAsync( continuous, page, ct ) );
                }
                else
                {
                    await window.RenderLivePdfAsync();
                }
            }

            await Task.WhenAll( motions ).WaitAsync( ct );
            return messages.Count == 0 ? UiText.SelectedSourcesAlignedPDFLinkageUsesPageAnchors : string.Join( " · ", messages );
        }
    }

    /// <summary>
    /// Records a synchronization result in the synchronization control's detail. Only a synchronization the reader asked for
    /// also writes the global status: automatic synchronization runs an interval after a caret or text change, and writing
    /// there would replace the message of a command that finished a moment earlier.
    /// </summary>
    private void SetSyncResult( string text, bool manual )
    {
        _syncDetail = text;
        if ( manual )
        {
            GlobalStatus.Text = text;
        }

        AlignmentMenu.Refresh();
    }

    private void RegisterSynchronizationCommands()
    {
        _commandRouter.Register( "sync",
            () =>
        {
            var sync = Commands[ "sync" ].OfType<Button>().Single( b => b.ContextMenu is not null );
            sync.ContextMenu!.Open( sync );
        } );
        SyncCommands commands = new( SetSyncMode, SelectSyncGroup );
        commands.Register( _commandRouter, () => StartSynchronization( true ), SyncUnavailable, ToggleSmoothSync );
    }
}
