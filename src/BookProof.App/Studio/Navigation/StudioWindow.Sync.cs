using Avalonia.Automation;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private static readonly ( string Id, string Label, SynchronizationMode Value )[] SyncModes = [
        ( "sync-locked", UiText.SyncLockedMenu, SynchronizationMode.Locked ),
        ( "sync-manual", UiText.SyncManualMenu, SynchronizationMode.Manual ) ];

    private static readonly ( string Id, string Label, SyncPanes Value )[] SyncGroups = [
        ( "sync-books", UiText.SyncBooksLabel, SyncPanes.Books ),
        ( "sync-pdf-original", UiText.SyncPdfOriginalLabel, SyncPanes.Pdf | SyncPanes.Original ),
        ( "sync-pdf-revision", UiText.SyncPdfRevisionLabel, SyncPanes.Pdf | SyncPanes.Revision ),
        ( "sync-all", UiText.SyncAllLabel, SyncPanes.All ) ];

    private static SyncPanes PaneFor( BookSide side ) => SyncPlanner.PaneFor( side );

    /// <summary>A synchronization menu item for a command; items made after the actions are attached also run it and leave with their view.</summary>
    private MenuItem SyncMenuItem( string id, string label, MenuItemToggleType toggle = MenuItemToggleType.None )
    {
        var item = new MenuItem
        {
            Header = label,
            Tag = id,
            ToggleType = toggle
        };
        Track( id, item );
        if ( !_actionsAttached )
            return item;
        item.Click += ( _, _ ) => StartCommand( id );
        Views.Register( () => Commands[ id ].Remove( item ) );
        return item;
    }

    /// <summary>The synchronization modes, pane groups, Sync now and the Code and Design scrolling link, as one menu.</summary>
    private void FillSyncMenu( ItemCollection items )
    {
        foreach ( var ( id, label, _ ) in SyncModes )
        {
            items.Add( SyncMenuItem( id, label, MenuItemToggleType.Radio ) );
        }

        items.Add( new Separator() );
        foreach ( var ( id, label, _ ) in SyncGroups )
        {
            items.Add( SyncMenuItem( id, label, MenuItemToggleType.Radio ) );
        }

        items.Add( new Separator() );
        var now = SyncMenuItem( "sync-now", UiText.SyncNow );
        now.InputGesture = new Avalonia.Input.KeyGesture( Avalonia.Input.Key.J, ShortcutConvention.Current.CommandKey | Avalonia.Input.KeyModifiers.Shift );
        items.Add( now );
        items.Add( SyncMenuItem( "split-scroll-link", UiText.LinkCodeAndDesignScrolling, MenuItemToggleType.CheckBox ) );
        items.Add( SyncMenuItem( "sync-smooth", UiText.SmoothSynchronizedScrolling, MenuItemToggleType.CheckBox ) );
    }

    private void UpdateSyncChoices<T>( ( string Id, string Label, T Value )[] choices, T current ) where T : Enum
    {
        foreach ( var ( id, _, value ) in choices )
        {
            foreach ( var item in ( Commands.GetValueOrDefault( id ) ?? [] ).OfType<MenuItem>() )
            {
                item.IsChecked = EqualityComparer<T>.Default.Equals( value, current );
            }
        }
    }

    private Button SyncControl()
    {
        var button = EditorModeButton( "sync", UiText.Sync );
        var menu = new ContextMenu
        {
            Placement = PlacementMode.TopEdgeAlignedRight
        };
        FillSyncMenu( menu.Items );
        button.ContextMenu = menu;
        return button;
    }

    private readonly List<( Button Sync, Button Lock )> _dividerSyncControls = [];

    /// <summary>
    /// The synchronization control in the middle of a divider between compared panes, where the panes it aligns meet. The sync
    /// button aligns the other panes with the active one now; the lock switches between locked and manual synchronization and
    /// is highlighted while synchronization is locked; the options button opens the synchronization menu. The divider stays
    /// draggable above and below the control.
    /// </summary>
    private Border DividerSyncControl( bool textPair )
    {
        var sync = DividerSyncButton( "sync", UiText.SyncNow, StudioClasses.Markers.DividerSyncNow );
        sync.Click += ( _, _ ) => StartCommand( "sync-now" );
        var locked = DividerSyncButton( "lock", UiText.SyncLocked, StudioClasses.DividerSyncLock );
        locked.Click += ( _, _ ) => StartCommand( State.EffectiveSyncMode == SynchronizationMode.Locked ? "sync-manual" : "sync-locked" );
        var options = DividerSyncButton( "more", UiText.SynchronizationOptions, StudioClasses.Markers.DividerSyncOptions );
        var menu = new MenuFlyout
        {
            Placement = PlacementMode.RightEdgeAlignedTop
        };
        FillSyncMenu( menu.Items );
        options.Flyout = menu;
        ToolTip.SetTip( options, UiText.SynchronizationOptions );
        _dividerSyncControls.Add( ( sync, locked ) );
        ShowDividerSync( sync, locked );
        UpdateSyncControls();
        var controls = new StackPanel
        {
            Children = { sync, locked }
        };
        if ( textPair )
        {
            controls.Children.Add( DividerUniformTypography( menu ) );
        }

        controls.Children.Add( options );
        return new Border
        {
            Classes = { StudioClasses.DividerSync },
            Child = controls
        };
    }

    /// <summary>
    /// The A=A switch of a divider between two text panes: it turns uniform comparison typography on and off directly and
    /// stays marked while it is on. Its settings join the divider's options menu. Only the comparison view changes; no
    /// CSS and no draft is touched.
    /// </summary>
    private Button DividerUniformTypography( MenuFlyout options )
    {
        var uniform = new Button
        {
            Content = Text( UiText.UniformTypographyMark ),
            Classes = { StudioClasses.DividerUniform }
        };
        AutomationProperties.SetName( uniform, UiText.UniformTypography );
        uniform.Click += ( _, _ ) => StartCommand( UniformTypographyCommand );
        var settings = new MenuItem
        {
            Header = UiText.UniformTypographySettings,
            Tag = UniformTypographySettingsCommand
        };
        settings.Click += ( _, _ ) => StartCommand( UniformTypographySettingsCommand );
        options.Items.Add( new Separator() );
        options.Items.Add( settings );
        options.Opening += ( _, _ ) => settings.IsEnabled = CommandUnavailable( UniformTypographySettingsCommand ) is null;

        _dividerUniformUpdates.Add( UpdateUniformToggle );
        Views.Register( () => _dividerUniformUpdates.Remove( UpdateUniformToggle ) );
        UpdateUniformToggle();
        return uniform;

        void UpdateUniformToggle()
        {
            var on = ActiveUniformComparison is not null;
            uniform.Classes.Set( StudioClasses.Locked, on );
            uniform.IsEnabled = CommandUnavailable( UniformTypographyCommand ) is null;
            ToolTip.SetTip( uniform, UiText.Format( UiText.TwoPartDetail, UiText.UniformTypography, on ? UiText.CommandStateOn : UiText.CommandStateOff ) );
        }
    }

    private readonly List<Action> _dividerUniformUpdates = [];

    private void ShowDividerUniformTypography()
    {
        foreach ( var show in _dividerUniformUpdates.ToArray() )
        {
            show();
        }
    }

    private static Button DividerSyncButton( string icon, string name, string role )
    {
        var button = new Button
        {
            Content = Glyph( icon ),
            Classes = { role }
        };
        AutomationProperties.SetName( button, name );
        return button;
    }

    private void ShowDividerSync( Button sync, Button locked )
    {
        var unavailable = SyncUnavailable();
        sync.IsEnabled = unavailable is null;
        ToolTip.SetTip( sync, unavailable ?? UiText.SyncNowHelp );
        var isLocked = State.EffectiveSyncMode == SynchronizationMode.Locked;
        locked.Classes.Set( StudioClasses.Locked, isLocked );
        ToolTip.SetTip( locked, isLocked ? UiText.LockedSynchronizationFollowNavigation : UiText.ManualSynchronizationKeepIndependentPositions );
    }

    private SyncPanes ActiveSyncPane => PdfFocused ? SyncPanes.Pdf : PaneFor( State.ActiveSide );

    private void SelectSyncGroup( SyncPanes group )
    {
        CancelSynchronization();
        State.SyncGroup = group;
        State.FollowPdf = group.HasFlag( SyncPanes.Pdf );
        UpdateSyncControls();
        UpdateLivePdfControls();
        GlobalStatus.Text = UiText.Format( UiText.SyncGroupExcludedPanesRemainIndependent, SyncGroups.Single( choice => choice.Value == group ).Label );
    }

    private void UpdateSyncControls()
    {
        var group = State.EffectiveSyncGroup;
        foreach ( var item in ( Commands.GetValueOrDefault( "split-scroll-link" ) ?? [] ).OfType<MenuItem>() )
        {
            item.IsVisible = SplitScrollingUnavailable() is null;
            item.IsChecked = State.IsSplitScrollLinked( State.ActiveSide );
            ToolTip.SetTip( item, UiText.LinkViewportsInsideThisSourceChangingThisPreferenceRetains );
        }
        UpdateSyncChoices( SyncGroups, group );
        UpdateSyncChoices( SyncModes, State.EffectiveSyncMode );
        foreach ( var item in ( Commands.GetValueOrDefault( "sync-smooth" ) ?? [] ).OfType<MenuItem>() )
        {
            item.IsChecked = State.SmoothSync;
        }

        foreach ( var ( sync, locked ) in _dividerSyncControls )
        {
            ShowDividerSync( sync, locked );
        }

        var unavailable = SyncUnavailable();
        foreach ( var control in Commands.GetValueOrDefault( "sync-now" ) ?? [] )
        {
            control.IsEnabled = unavailable is null;
            ToolTip.SetTip( control, unavailable ?? UiText.SyncNowHelp );
        }
        var text = UiText.Format( UiText.SyncGroupHelp, SyncModeCaption( State.EffectiveSyncMode ), SyncGroups.Single( choice => choice.Value == group ).Label, _syncDetail ?? unavailable ?? UiText.SyncIndependenceHelp );
        foreach ( var control in Commands.GetValueOrDefault( "sync" ) ?? [] )
        {
            Describe( control, UiText.SynchronizationOptions, text );
        }
    }

    private void ToggleSmoothSync()
    {
        State.SmoothSync = !State.SmoothSync;
        if ( !State.SmoothSync )
        {
            _syncScroll.StopAll();
        }

        UpdateSyncControls();
        GlobalStatus.Text = State.SmoothSync ? UiText.SmoothSyncOn : UiText.SmoothSyncOff;
    }

    private static string SyncModeCaption( SynchronizationMode mode ) => mode == SynchronizationMode.Locked ? UiText.SyncLocked : UiText.SyncManual;

    private void SetSyncMode( SynchronizationMode mode )
    {
        CancelSynchronization();
        State.SyncMode = mode;
        State.SyncScrolling = mode == SynchronizationMode.Locked;
        _syncDetail = mode == SynchronizationMode.Locked ? UiText.SyncAutomaticNavigation : UiText.SyncIndependentPositions;
        UpdateSyncControls();
        GlobalStatus.Text = UiText.Format( UiText.Sync2, SyncModeCaption( mode ), _syncDetail );
    }

    private SyncPanes VisibleSyncPanes =>
        ( Views[ BookSide.Original ].Host is not null ? SyncPanes.Original : 0 ) | ( Views[ BookSide.Revision ].Host is not null ? SyncPanes.Revision : 0 ) |
        ( State is { Mode: WorkMode.Compare, ThreeWay: true } && _scan.PageCount > 0 ? SyncPanes.Pdf : 0 );

    private string? SyncUnavailable()
    {
        var available = State.EffectiveSyncGroup & VisibleSyncPanes;
        if ( !available.HasFlag( ActiveSyncPane ) )
            return UiText.TheActivePaneIsOutsideTheVisibleSynchronizationGroup;
        foreach ( var side in Enum.GetValues<BookSide>() )
        {
            if ( available.HasFlag( PaneFor( side ) ) && Session.BookFor( side ) is { } book && State.ResourceFor( side, book ) is null )
                return UiText.OpenADocumentInEachSelectedBookSourceBefore;
        }

        var count = Enum.GetValues<SyncPanes>().Where( v => v is SyncPanes.Original or SyncPanes.Revision or SyncPanes.Pdf ).Count( v => available.HasFlag( v ) );
        return count < 2 ? UiText.ShowAndLoadAtLeastTwoSelectedSourcesTo : null;
    }

    // Session: reset by CancelSynchronization.
    private readonly LatestOperation _syncWork = new();
    private readonly SyncScrollAnimator _syncScroll = new();
    private readonly SuppressionScope _synchronizing = new();

    /// <summary>A locked synchronization is waiting for its interval; later scrolls let it take their reading instead of restarting it.</summary>
    private bool _syncWaiting;
    private string? _syncDetail;
    private readonly Dictionary<BookSide, bool> _syncReading = [];
    // Session: reset by RetireNavigationMap.
    private readonly LatestOperation _navigationMapWork = new();
    private NavigationInput? _navigationBefore, _navigationAfter;
    private PdfTextLayer? _navigationPdf;
    internal Task SynchronizationTask = Task.CompletedTask;

    private void CancelSynchronization()
    {
        _syncWaiting = false;
        _syncWork.Cancel();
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
        _bookRevealReads.Clear();
        _syncDetail = null;
    }

    private void NavigationChanged( BookSide side, bool reading, bool explicitReveal = false )
    {
        if ( _rendering.Suppressed || _restoringLocations.Suppressed || _capturingWorkspaceReading.Suppressed || _synchronizing.Suppressed || _applyingChangeNavigation.Suppressed || _closed || FileWriteInProgress || ActiveSyncPane != PaneFor( side ) )
            return;
        switch ( reading )
        {
            case false when !explicitReveal:
                _bookRevealReads.Remove( side );
                break;
            case true when _bookRevealReads.Contains( side ):
            // Reflow/caret visibility can emit scroll events while an explicit change is loading.
            // Actual pointer input cancels that navigation at the source pane boundary instead.
            case true when !SelectedChangeTask.IsCompleted && _changeWork.IsRunning:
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
        if ( State is not { EffectiveSyncMode: SynchronizationMode.Locked, SyncScrolling: true } || SyncUnavailable() is not null )
            return;
        // While the reader keeps scrolling, the waiting synchronization takes the latest reading when its interval ends,
        // so followers move at that pace during the scroll instead of only after it stops.
        if ( _syncWaiting && !SynchronizationTask.IsCompleted )
            return;
        StartSynchronization( false );
    }

    private Task StartSynchronization( bool manual )
    {
        CancelSynchronization();
        SynchronizationTask = SynchronizeAsync( manual, _syncWork.Begin() );
        return SynchronizationTask;
    }

    private static bool SameNavigationInput( NavigationInput? a, NavigationInput? b ) => a is null || b is null ? a == b :
        a.Name == b.Name && a.Documents.SequenceEqual( b.Documents ) && ReferenceEquals( a.Resources, b.Resources );

    /// <summary>
    /// The navigation map of the current books and valid drafts. Synchronization, position status and change navigation wait
    /// for one background build: cancelling any of them leaves the build running, so a book that takes seconds to map still
    /// synchronizes while its panes keep scrolling. Only new inputs or closing the books retire a build.
    /// </summary>
    private async Task<NavigationMap> GetNavigationMapAsync( CancellationToken ct, Action? waiting = null )
    {
        while ( true )
        {
            // A closed window has retired its map; work that resumes afterwards stops instead of building another.
            if ( _closed )
            {
                throw new OperationCanceledException( ct );
            }

            var build = CurrentNavigationMapBuild();
            if ( !build.IsCompleted )
            {
                waiting?.Invoke();
            }

            var map = await build.WaitAsync( ct );
            if ( ReferenceEquals( build, NavigationMapBuild ) )
                return map;
        }
    }

    private Task<NavigationMap> CurrentNavigationMapBuild()
    {
        var before = Capture( BookSide.Original );
        var after = Capture( BookSide.Revision );
        var pdf = _pdfText;
        if ( NavigationMapBuild is { IsFaulted: false, IsCanceled: false } current && SameNavigationInput( before, _navigationBefore ) && SameNavigationInput( after, _navigationAfter )
            && ReferenceEquals( pdf, _navigationPdf ) )
            return current;
        RetireNavigationMap();
        var work = _navigationMapWork.Begin().Token;
        _navigationBefore = before;
        _navigationAfter = after;
        _navigationPdf = pdf;
        return NavigationMapBuild = Task.Run( () => new NavigationMap( before, after, pdf, work ), work );
        NavigationInput? Capture( BookSide side ) => Session.BookFor( side ) is { } book ? NavigationInput.Capture( book, Session.Buffers.Where( b => b.Side == side ) ) : null;
    }

    /// <summary>The navigation map build that synchronization currently waits for, if any.</summary>
    internal Task<NavigationMap>? NavigationMapBuild { get; private set; }

    /// <summary>Cancels the current map build and disposes its map once the build has finished; callers waiting for it build again.</summary>
    private void RetireNavigationMap()
    {
        if ( NavigationMapBuild is not { } build )
            return;
        _navigationMapWork.Cancel();
        _ = build.ContinueWith( finished =>
        {
            if ( finished.IsCompletedSuccessfully )
            {
                finished.Result.Dispose();
            }
        },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default );
        NavigationMapBuild = null;
        _navigationBefore = _navigationAfter = null;
        _navigationPdf = null;
    }

    private async Task SynchronizeAsync( bool manual, LatestOperation.Ticket operation )
    {
        using var lifetime = operation;
        var ct = operation.Token;
        try
        {
            if ( !manual )
            {
                _syncWaiting = true;
                try
                {
                    await Task.Delay( Options.Timing.SynchronizationMilliseconds, ct );
                }
                finally
                {
                    _syncWaiting = false;
                }
            }

            if ( SyncUnavailable() is { } unavailable )
            {
                if ( manual )
                {
                    SetSyncResult( unavailable, manual );
                }

                return;
            }
            var leader = ActiveSyncPane;
            var side = State.ActiveSide;
            var group = State.EffectiveSyncGroup & VisibleSyncPanes;
            var path = leader == SyncPanes.Pdf ? null : State.ResourceFor( side, Session.BookFor( side )! );
            var reading = leader != SyncPanes.Pdf && _syncReading.GetValueOrDefault( side );
            if ( reading && State.ReadingResources.TryGetValue( side, out var readingPath ) )
            {
                path = readingPath;
            }

            var ( location, fraction ) = NavigationPosition( side, path, reading );
            if ( leader != SyncPanes.Pdf && location is null )
            {
                SetSyncResult( UiText.NoSemanticLocationInTheActiveDocumentSelectText, manual );
                return;
            }
            if ( leader != SyncPanes.Pdf && Session.FindBuffer( side, location!.Path ) is { Error: not null } && ( !reading || path is not null && State.ViewFor( side, path ).ActiveSubview == EditorView.Code ) )
            {
                SetSyncResult( UiText.ActiveSourceDraftIsInvalidFixItBeforeAligning, manual );
                return;
            }
            var map = await GetNavigationMapAsync( ct, () => SetSyncResult( UiText.SyncPreparing, manual ) );
            ct.ThrowIfCancellationRequested();
            if ( !operation.IsCurrent || ActiveSyncPane != leader || group != ( State.EffectiveSyncGroup & VisibleSyncPanes ) )
                return;
            var plan = SyncPlanner.Plan( map, leader, group, location, Session.Project.PdfPage, Session.Project.PageMapping, _scan.PageCount );
            var messages = plan.Messages.ToList();
            var motions = ApplySyncTargets( plan.Targets, fraction, reading, messages, ct );
            if ( plan.PdfPage is { } page && page != Session.Project.PdfPage )
            {
                Session.ShowPdfPage( page );
                if ( State.SmoothSync && _livePdfContinuous is { } continuous )
                {
                    motions.Add( MoveContinuousPdfAsync( continuous, page, ct ) );
                }
                else
                {
                    await RenderLivePdfAsync();
                }
            }

            await Task.WhenAll( motions ).WaitAsync( ct );
            if ( ct.IsCancellationRequested || !operation.IsCurrent )
                return;
            SetSyncResult( messages.Count == 0 ? UiText.SelectedSourcesAlignedPDFLinkageUsesPageAnchors : string.Join( " · ", messages ), manual );
        }
        catch ( OperationCanceledException )
        {
        }
        catch ( Exception ex )
        {
            var failure = OperationFailure( ex, UiText.SyncScrolling, UiText.SynchronizationFailed );
            if ( !ct.IsCancellationRequested && failure is not null )
            {
                // A failure is reported in the global status even after automatic synchronization, so it is never hidden.
                SetSyncResult( failure, manual: true );
            }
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
                        messages.Add( UiText.Format( UiText.SyncRetainedInvalidDraft, SideCaption( target.Location.Side ) ) );
                        continue;
                    }
                    if ( PositionSynchronizedBook( buffer, target.Location, fraction, !reading, operation ) is { } motion )
                    {
                        motions.Add( motion );
                    }

                    if ( target.Approximate )
                    {
                        messages.Add( UiText.Format( UiText.SyncApproximateMatch, SideCaption( target.Location.Side ) ) );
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

        UpdateSyncControls();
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

        State.ActiveResources[ side ] = path;
        if ( State.ActiveSide == side )
        {
            State.ActivePath = path;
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
            var offset = ResolveSourceOffset( buffer, location, 0 );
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
        foreach ( var ( id, _, group ) in SyncGroups )
        {
            _commandRouter.Register( id, () => SelectSyncGroup( group ) );
        }
        foreach ( var ( id, _, mode ) in SyncModes )
        {
            _commandRouter.Register( id, () => SetSyncMode( mode ) );
        }
        _commandRouter.Register( "sync-now", () => StartSynchronization( true ), SyncUnavailable );
        _commandRouter.Register( "sync-smooth", ToggleSmoothSync );
    }
}
