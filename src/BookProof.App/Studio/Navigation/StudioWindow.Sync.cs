using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;

namespace BookProof.App;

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

    private void AddSyncChoices<T>( ContextMenu menu, ( string Id, string Label, T Value )[] choices )
    {
        foreach ( var ( id, label, _ ) in choices )
        {
            var item = new MenuItem
            {
                Header = label,
                Tag = id,
                ToggleType = MenuItemToggleType.Radio
            };
            Track( id, item );
            menu.Items.Add( item );
        }

        menu.Items.Add( new Separator() );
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

    private Control SyncControl()
    {
        var button = EditorModeButton( "sync", UiText.Sync );
        var menu = new ContextMenu
        {
            Placement = PlacementMode.TopEdgeAlignedRight
        };
        AddSyncChoices( menu, SyncModes );
        AddSyncChoices( menu, SyncGroups );
        var now = new MenuItem
        {
            Header = UiText.SyncNow,
            InputGesture = new Avalonia.Input.KeyGesture( Avalonia.Input.Key.J, ShortcutConvention.Current.CommandKey | Avalonia.Input.KeyModifiers.Shift )
        };
        Track( "sync-now", now );
        menu.Items.Add( now );
        var split = new MenuItem
        {
            Header = UiText.LinkCodeAndDesignScrolling,
            ToggleType = MenuItemToggleType.CheckBox
        };
        Track( "split-scroll-link", split );
        menu.Items.Add( split );
        button.ContextMenu = menu;
        return button;
    }

    private readonly List<( Button Sync, ToggleButton Lock )> _dividerSyncControls = [];
    private bool _showingDividerSync;

    /// <summary>
    /// The synchronization control on a divider between compared panes: clicking it aligns the other panes with the active one
    /// now, and hovering or focusing it shows the lock that switches between locked and manual synchronization.
    /// </summary>
    private Control DividerSyncControl()
    {
        var sync = new Button
        {
            Content = Glyph( "sync" ),
            Classes = { "studio-divider-sync-now" }
        };
        AutomationProperties.SetName( sync, UiText.SyncNow );
        sync.Click += async ( _, _ ) => await ExecuteAsync( "sync-now" );
        var locked = new ToggleButton
        {
            Content = Glyph( "lock" ),
            Classes = { "studio-divider-sync-lock" }
        };
        AutomationProperties.SetName( locked, UiText.SyncLocked );
        locked.IsCheckedChanged += async ( _, _ ) =>
        {
            if ( !_showingDividerSync )
            {
                await ExecuteAsync( locked.IsChecked == true ? "sync-locked" : "sync-manual" );
            }
        };
        _dividerSyncControls.Add( ( sync, locked ) );
        ShowDividerSync( sync, locked );
        return new StackPanel
        {
            Classes = { "studio-divider-sync" },
            Children = { sync, locked }
        };
    }

    private void ShowDividerSync( Button sync, ToggleButton locked )
    {
        var unavailable = SyncUnavailable();
        sync.IsEnabled = unavailable is null;
        ToolTip.SetTip( sync, unavailable ?? UiText.SyncNowHelp );
        _showingDividerSync = true;
        try
        {
            locked.IsChecked = State.EffectiveSyncMode == SynchronizationMode.Locked;
        }
        finally
        {
            _showingDividerSync = false;
        }
        ToolTip.SetTip( locked, locked.IsChecked == true ? UiText.LockedSynchronizationFollowNavigation : UiText.ManualSynchronizationKeepIndependentPositions );
    }

    private SyncPanes ActiveSyncPane => _pdfFocused ? SyncPanes.Pdf : PaneFor( State.ActiveSide );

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
        ( State.Mode == WorkMode.Compare && State.ThreeWay && _scan.PageCount > 0 ? SyncPanes.Pdf : 0 );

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

    private readonly LatestOperation _syncWork = new();
    private bool _synchronizing;
    private string? _syncDetail;
    private readonly Dictionary<BookSide, bool> _syncReading = [];
    private NavigationMap? _navigationMap;
    private NavigationInput? _navigationBefore, _navigationAfter;
    internal Task SynchronizationTask = Task.CompletedTask;

    private void CancelSynchronization()
    {
        _syncWork.Cancel();
        CancelChangeNavigation();
    }

    private void DisposeSynchronization()
    {
        CancelSynchronization();
        CancelPositionStatus();
        _navigationMap?.Dispose();
        _navigationMap = null;
        _navigationBefore = _navigationAfter = null;
        _syncReading.Clear();
        _bookRevealReads.Clear();
        _syncDetail = null;
    }

    private void NavigationChanged( BookSide side, bool reading, bool explicitReveal = false )
    {
        if ( _rendering || _restoringLocations || _capturingWorkspaceReading || _synchronizing || _applyingChangeNavigation || _closed || FileWriteInProgress || ActiveSyncPane != PaneFor( side ) )
            return;
        if ( !reading && !explicitReveal )
        {
            _bookRevealReads.Remove( side );
        }

        if ( reading && _bookRevealReads.Contains( side ) )
            return;
        // Reflow/caret visibility can emit scroll events while an explicit change is loading.
        // Actual pointer input cancels that navigation at the source pane boundary instead.
        if ( reading && !SelectedChangeTask.IsCompleted && _changeWork.IsRunning )
            return;
        CancelChangeNavigation();
        _syncReading[ side ] = reading;
        SynchronizeIfLocked();
    }

    private void PdfNavigationChanged()
    {
        if ( _rendering || _restoringLocations || _synchronizing || _closed || FileWriteInProgress )
            return;
        CancelChangeNavigation();
        ActivatePdfSource();
        SynchronizeIfLocked();
    }

    private void SynchronizeIfLocked()
    {
        if ( State.EffectiveSyncMode == SynchronizationMode.Locked && State.SyncScrolling && SyncUnavailable() is null )
        {
            StartSynchronization( false );
        }
    }

    private Task StartSynchronization( bool manual )
    {
        CancelSynchronization();
        SynchronizationTask = SynchronizeAsync( manual, _syncWork.Begin() );
        return SynchronizationTask;
    }

    private static bool SameNavigationInput( NavigationInput? a, NavigationInput? b ) => a is null || b is null ? a == b :
        a.Name == b.Name && a.Documents.SequenceEqual( b.Documents ) && ReferenceEquals( a.Resources, b.Resources );

    private async Task<NavigationMap> GetNavigationMapAsync( CancellationToken ct )
    {
        NavigationInput? Capture( BookSide side ) => Session.BookFor( side ) is { } book ? NavigationInput.Capture( book, Session.Buffers.Where( b => b.Side == side ) ) : null;
        var before = Capture( BookSide.Original );
        var after = Capture( BookSide.Revision );
        if ( _navigationMap is not null && SameNavigationInput( before, _navigationBefore ) && SameNavigationInput( after, _navigationAfter ) )
            return _navigationMap;
        var map = await Task.Run( () => new NavigationMap( before, after, ct ), ct );
        if ( ct.IsCancellationRequested )
        {
            map.Dispose();
            ct.ThrowIfCancellationRequested();
        }
        _navigationMap?.Dispose();
        _navigationMap = map;
        _navigationBefore = before;
        _navigationAfter = after;
        return map;
    }

    private async Task SynchronizeAsync( bool manual, LatestOperation.Ticket operation )
    {
        using var lifetime = operation;
        var ct = operation.Token;
        try
        {
            if ( !manual )
            {
                await Task.Delay( Options.Timing.SynchronizationMilliseconds, ct );
            }

            if ( SyncUnavailable() is { } unavailable )
            {
                if ( manual )
                {
                    SetSyncResult( unavailable );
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
                SetSyncResult( UiText.NoSemanticLocationInTheActiveDocumentSelectText );
                return;
            }
            if ( leader != SyncPanes.Pdf && Session.FindBuffer( side, location!.Path ) is { Error: not null } && ( !reading || path is not null && State.ViewFor( side, path ).ActiveSubview == EditorView.Code ) )
            {
                SetSyncResult( UiText.ActiveSourceDraftIsInvalidFixItBeforeAligning );
                return;
            }
            var map = await GetNavigationMapAsync( ct );
            ct.ThrowIfCancellationRequested();
            if ( !operation.IsCurrent || ActiveSyncPane != leader || group != ( State.EffectiveSyncGroup & VisibleSyncPanes ) )
                return;
            var plan = SyncPlanner.Plan( map, leader, group, location, Session.Project.PdfPage, Session.Project.PageMapping, _scan.PageCount );
            var messages = plan.Messages.ToList();
            ApplySyncTargets( plan.Targets, fraction, reading, messages );
            if ( plan.PdfPage is { } page && page != Session.Project.PdfPage )
            {
                Session.ShowPdfPage( page );
                await RenderLivePdfAsync();
            }
            if ( ct.IsCancellationRequested || !operation.IsCurrent )
                return;
            SetSyncResult( messages.Count == 0 ? UiText.SelectedSourcesAlignedPDFLinkageUsesPageAnchors : string.Join( " · ", messages ) );
        }
        catch ( OperationCanceledException )
        {
        }
        catch ( Exception ex )
        {
            var failure = OperationFailure( ex, UiText.SyncScrolling, UiText.SynchronizationFailed );
            if ( !ct.IsCancellationRequested && failure is not null )
            {
                SetSyncResult( failure );
            }
        }
    }

    private void ApplySyncTargets( IReadOnlyList<NavigationTarget> targets, double fraction, bool reading, List<string> messages )
    {
        _synchronizing = true;
        _restoringLocations = true;
        try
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
                if ( buffer.Error is not null && ( targetView.Editor is EditorView.Code or EditorView.Split ) )
                {
                    messages.Add( UiText.Format( UiText.SyncRetainedInvalidDraft, SideCaption( target.Location.Side ) ) );
                    continue;
                }
                PositionSynchronizedBook( buffer, target.Location, fraction, !reading );
                if ( target.Approximate )
                {
                    messages.Add( UiText.Format( UiText.SyncApproximateMatch, SideCaption( target.Location.Side ) ) );
                }
            }
            UpdateLayout();
        }
        finally
        {
            _restoringLocations = false;
            _synchronizing = false;
        }
    }

    private void SetSyncResult( string text )
    {
        _syncDetail = text;
        GlobalStatus.Text = text;
        UpdateSyncControls();
    }

    private string? SynchronizedLocationUnavailable( DocumentLocation location ) =>
        Session.BookFor( location.Side )?.FindDocument( location.Path ) is null ?
            UiText.Format( UiText.HTMLSourceIsUnavailable, location.Side, location.Path ) : null;

    private void PositionSynchronizedBook( SourceBuffer buffer, DocumentLocation location, double fraction, bool selection )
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
            if ( !_pdfFocused )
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
        if ( location.BlockIndex is { } block )
        {
            var target = Views[ side ].ScrollDesignBlock( path, block, fraction );
            if ( selection && EditableDesignParagraph.DisplayOf( target ) is { } display )
            {
                DesignTextSelection.Select( display, location.TextOffset, location.TextOffset );
            }
        }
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
    }
}
