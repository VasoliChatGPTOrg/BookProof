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
    private SyncCoordinator Synchronizer => _coordinator ??= new( new SyncHost( this ), Maps );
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
        CancelPositionStatus();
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

    private sealed class SyncHost( StudioWindow window ) : ISyncHost
    {
        public EditingSession Session => window.Session;
        public SyncPanes Active => window.ActiveSyncPane;
        public SyncPanes Visible => window.VisibleSyncPanes;
        public int PageCount => window._scan.PageCount;
        public int Interval => window.Options.Timing.SynchronizationMilliseconds;

        public bool Reading( BookSide side ) => window._syncReading.GetValueOrDefault( side );

        public string? Unavailable() => window.SyncUnavailable();

        public ( DocumentLocation? Location, double Fraction ) Position( BookSide side, string? path, bool reading ) =>
            window.NavigationPosition( side, path, reading );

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
            var motions = window.ApplySyncTargets( plan.Targets, fraction, reading, messages, ct );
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

    /// <summary>Positions the followers and returns the motions, owned by <paramref name="operation"/>, that bring smooth followers onto their targets.</summary>
    private List<Task> ApplySyncTargets( IReadOnlyList<NavigationTarget> targets, double fraction, bool reading, List<string> messages, CancellationToken operation )
    {
        var motions = new List<Task>();
        using ( _synchronizing.Enter() )
        {
            using ( _restoringLocations.Enter() )
            {
                foreach ( var target in targets )
                {
                    if ( SynchronizedLocationUnavailable( target.Location ) is { } unavailableLocation )
                    {
                        messages.Add( unavailableLocation );
                        continue;
                    }
                    var buffer = Session.Open( target.Location.Side, target.Location.Path );
                    var targetView = State.ViewFor( target.Location.Side, target.Location.Path );
                    if ( buffer.Error is not null && targetView.Editor is EditorView.Code or EditorView.Split )
                    {
                        messages.Add( UiText.Format( UiText.SyncRetainedInvalidDraft, UiText.Caption( target.Location.Side ) ) );
                        continue;
                    }
                    if ( PositionSynchronizedBook( buffer, target.Location, fraction, !reading, operation ) is { } motion )
                    {
                        motions.Add( motion );
                    }

                    if ( target.Approximate )
                    {
                        messages.Add( UiText.Format( UiText.SyncApproximateMatch, UiText.Caption( target.Location.Side ) ) );
                    }
                }
                UpdateLayout();
            }
        }
        return motions;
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

    private string? SynchronizedLocationUnavailable( DocumentLocation location ) =>
        Session.BookFor( location.Side )?.FindDocument( location.Path ) is null ?
            UiText.Format( UiText.HTMLSourceIsUnavailable, location.Side, location.Path ) : null;

    /// <summary>
    /// Positions a follower book; a smooth Design follower returns the motion that brings it onto the target, which stops where
    /// it is when <paramref name="operation"/> is cancelled.
    /// </summary>
    private Task? PositionSynchronizedBook( SourceBuffer buffer, DocumentLocation location, double fraction, bool selection, CancellationToken operation )
    {
        var side = location.Side;
        var path = location.Path;
        var view = State.ViewFor( side, path );
        var previousPath = State.ActiveResources.GetValueOrDefault( side );
        var resourceChanged = previousPath != path;
        if ( resourceChanged && previousPath is not null )
        {
            view.Editor ??= State.ViewFor( side, previousPath ).Editor;
        }

        if ( RememberSideDocument( side, path ) )
        {
            if ( !PdfFocused )
            {
                State.Editor = view.Editor ?? EditorView.Design;
            }

            UpdateActiveDocumentTabs();
        }
        var rendered = Views[ side ].Editors.ContainsKey( path ) || Views[ side ].HasDesign( path );
        var scope = State.ScopeFor( side, Session.BookFor( side )! );
        if ( resourceChanged && scope == BookViewScope.CurrentHtml || scope == BookViewScope.EntireEpub && !rendered )
        {
            RebuildBookPane( side );
        }

        if ( selection )
        {
            view.Position = location;
            view.Selection = new( location, location );
            view.SelectionStart = view.SelectionEnd = location.SourceOffset ?? 0;
        }
        StoreReading( new( location, fraction ) );
        if ( Views[ side ].Editors.TryGetValue( path, out var code ) )
        {
            var offset = Linked.ResolveSourceOffset( buffer, location, 0 );
            if ( selection )
            {
                code.Select( offset, 0 );
                code.CaretOffset = offset;
            }
            Views[ side ].ScrollCodeLine( code, offset, fraction );
        }
        if ( location.BlockIndex is not { } block )
            return null;
        var views = Views[ side ];
        Task? motion = null;
        Control? target;
        if ( State.SmoothSync && views.DesignScroll is { } scroll && views.DesignBlockOffset( path, block, fraction ) is not null )
        {
            views.TryGetDesignBlock( ( path, block ), out target );
            motion = _syncScroll.MoveAsync( scroll,
                () => scroll.Offset.Y,
                offset => scroll.Offset = new( scroll.Offset.X, offset ),
                () => ReferenceEquals( views.DesignScroll, scroll ) ? views.DesignBlockOffset( path, block, fraction ) : null,
                () => scroll.Viewport.Height,
                operation );
        }
        else
        {
            target = views.ScrollDesignBlock( path, block, fraction );
        }

        if ( selection && EditableDesignParagraph.DisplayOf( target ) is { } display )
        {
            DesignTextSelection.Select( display, location.TextOffset, location.TextOffset );
        }

        return motion;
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
