using Avalonia.VisualTree;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private static readonly ( string Id, string Label, SyncPanes Group )[] SyncGroups = [
        ( "sync-books",UiText.SyncBooksLabel,SyncPanes.Books ),
        ( "sync-pdf-original",UiText.SyncPdfOriginalLabel,SyncPanes.Pdf | SyncPanes.Original ),
        ( "sync-pdf-revision",UiText.SyncPdfRevisionLabel,SyncPanes.Pdf | SyncPanes.Revision ),
        ( "sync-all",UiText.SyncAllLabel,SyncPanes.All ) ];

    private Control SyncControl()
    {
        var button = EditorModeButton( "sync", UiText.Sync );
        var menu = new ContextMenu
        {
            Placement = PlacementMode.TopEdgeAlignedRight
        };
        foreach ( var ( id, label ) in new[]
        {
            ( "sync-locked", UiText.SyncLockedMenu ),
            ( "sync-manual", UiText.SyncManualMenu )
        } )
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
        foreach ( var ( id, label, _ ) in SyncGroups )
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
        var now = new MenuItem
        {
            Header = UiText.SyncNow,
            InputGesture = new Avalonia.Input.KeyGesture( Avalonia.Input.Key.J, Avalonia.Input.KeyModifiers.Control | Avalonia.Input.KeyModifiers.Shift )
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

    private SyncPanes ActiveSyncPane => _pdfFocused ? SyncPanes.Pdf : State.ActiveSide == BookSide.Original ? SyncPanes.Original : SyncPanes.Revision;

    private void SelectSyncGroup( SyncPanes group )
    {
        CancelSynchronization();
        State.SyncGroup = group;
        State.FollowPdf = group.HasFlag( SyncPanes.Pdf );
        UpdateSyncControls();
        UpdateLivePdfControls();
        GlobalStatus.Text = UiText.Format( UiText.SyncGroupExcludedPanesRemainIndependent, SyncGroups.Single( g => g.Group == group ).Label );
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
        foreach ( var ( id, _, value ) in SyncGroups )
        {
            foreach ( var item in ( Commands.GetValueOrDefault( id ) ?? [] ).OfType<MenuItem>() )
            {
                item.IsChecked = value == group;
            }
        }

        foreach ( var ( id, mode ) in new[]
        {
            ( "sync-locked", SynchronizationMode.Locked ),
            ( "sync-manual", SynchronizationMode.Manual )
        } )
        {
            foreach ( var item in ( Commands.GetValueOrDefault( id ) ?? [] ).OfType<MenuItem>() )
            {
                item.IsChecked = State.EffectiveSyncMode == mode;
            }
        }

        var unavailable = SyncUnavailable();
        foreach ( var control in Commands.GetValueOrDefault( "sync-now" ) ?? [] )
        {
            control.IsEnabled = unavailable is null;
            ToolTip.SetTip( control, unavailable ?? UiText.SyncNowHelp );
        }
        var text = UiText.Format( UiText.SyncGroupHelp, SyncModeCaption( State.EffectiveSyncMode ), SyncGroups.Single( g => g.Group == group ).Label, _syncDetail ?? unavailable ?? UiText.SyncIndependenceHelp );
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
        ( State.Mode == WorkMode.Compare && State.ThreeWay && _livePdfCount > 0 ? SyncPanes.Pdf : 0 );

    private string? SyncUnavailable()
    {
        var available = State.EffectiveSyncGroup & VisibleSyncPanes;
        if ( !available.HasFlag( ActiveSyncPane ) )
            return UiText.TheActivePaneIsOutsideTheVisibleSynchronizationGroup;
        foreach ( var ( side, pane ) in new[]
        {
            ( BookSide.Original, SyncPanes.Original ),
            ( BookSide.Revision, SyncPanes.Revision )
        } )
        {
            if ( available.HasFlag( pane ) && Session.BookFor( side ) is { } book && State.ResourceFor( side, book ) is null )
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
        if ( _rendering || _restoringLocations || _capturingWorkspaceReading || _synchronizing || _applyingChangeNavigation || _closed || FileWriteInProgress || ActiveSyncPane != ( side == BookSide.Original ? SyncPanes.Original : SyncPanes.Revision ) )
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
        if ( State.EffectiveSyncMode == SynchronizationMode.Locked && State.SyncScrolling && SyncUnavailable() is null )
        {
            StartSynchronization( false );
        }
    }

    private void PdfNavigationChanged()
    {
        if ( _rendering || _restoringLocations || _synchronizing || _closed || FileWriteInProgress )
            return;
        CancelChangeNavigation();
        ActivatePdfSource();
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
        var before = Session.Project.Before is { } original ? NavigationInput.Capture( original, Session.Buffers.Where( b => b.Side == BookSide.Original ) ) : null;
        var after = Session.Project.After is { } revision ? NavigationInput.Capture( revision, Session.Buffers.Where( b => b.Side == BookSide.Revision ) ) : null;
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
            if ( leader != SyncPanes.Pdf && Session.Buffers.FirstOrDefault( b => b.Side == side && b.Path == location!.Path ) is { Error: not null } && ( !reading || path is not null && State.ViewFor( side, path ).ActiveSubview == EditorView.Code ) )
            {
                SetSyncResult( UiText.ActiveSourceDraftIsInvalidFixItBeforeAligning );
                return;
            }
            var map = await GetNavigationMapAsync( ct );
            ct.ThrowIfCancellationRequested();
            if ( !operation.IsCurrent || ActiveSyncPane != leader || group != ( State.EffectiveSyncGroup & VisibleSyncPanes ) )
                return;
            var ( targets, pdfPage, messages ) = MapSyncTargets( map, leader, group, location );
            ApplySyncTargets( targets, fraction, reading, messages );
            if ( pdfPage is { } page && page != Session.Project.PdfPage )
            {
                Session.Project.PdfPage = page;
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
            if ( !ct.IsCancellationRequested )
            {
                SetSyncResult( UiText.Format( UiText.SynchronizationFailed, ex.Message ) );
            }
        }
    }

    private ( List<NavigationTarget> Targets, int? PdfPage, List<string> Messages ) MapSyncTargets(
        NavigationMap map, SyncPanes leader, SyncPanes group, DocumentLocation? location )
    {
        var targets = new List<NavigationTarget>();
        var messages = new List<string>();
        int? pdfPage = null;
        foreach ( var targetSide in Enum.GetValues<BookSide>() )
        {
            var flag = targetSide == BookSide.Original ? SyncPanes.Original : SyncPanes.Revision;
            if ( flag == leader || !group.HasFlag( flag ) )
                continue;
            var target = leader == SyncPanes.Pdf ? map.FromPdf( Session.Project.PdfPage, Session.Project.PageMapping, targetSide ) : map.Map( location!, targetSide );
            if ( target is null )
            {
                messages.Add( UiText.Format( UiText.SyncNoTargetAnchor, SideCaption( targetSide ) ) );
            }
            else
            {
                targets.Add( target );
            }
        }
        if ( leader != SyncPanes.Pdf && group.HasFlag( SyncPanes.Pdf ) )
        {
            var marker = map.PageFor( location! );
            var resolved = marker is null ? null : Session.Project.PageMapping.Resolve( marker, map.OriginalPages );
            if ( resolved is >= 1 && resolved <= _livePdfCount )
            {
                pdfPage = resolved;
            }
            else
            {
                messages.Add( marker is null ? UiText.SyncNoPdfMarker : UiText.SyncNeedsPdfCalibration );
            }
        }
        return ( targets, pdfPage, messages );
    }

    private void ApplySyncTargets( List<NavigationTarget> targets, double fraction, bool reading, List<string> messages )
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
                PositionSynchronizedBook( target.Location, fraction, !reading );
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
        Session.BookFor( location.Side )?.AllDocuments.Any( d => d.Path == location.Path ) != true ?
            UiText.Format( UiText.HTMLSourceIsUnavailable, location.Side, location.Path ) : null;

    private void PositionSynchronizedBook( DocumentLocation location, double fraction, bool selection )
    {
        var side = location.Side;
        var path = location.Path;
        var view = State.ViewFor( side, path );
        var buffer = Session.Open( side, path );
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
        if ( resourceChanged && State.Scope == BookViewScope.CurrentHtml || State.Scope == BookViewScope.EntireEpub && !rendered )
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
            var line = code.Document.GetLineByOffset( offset ).LineNumber;
            if ( selection )
            {
                code.Select( offset, 0 );
                code.CaretOffset = offset;
            }
            var y = ( line - 1 + fraction ) * code.TextArea.TextView.DefaultLineHeight;
            if ( Views[ side ].CodeScroll is { Content: Control content } outer )
            {
                outer.Offset = new( outer.Offset.X, ( code.TranslatePoint( default, content )?.Y ?? 0 ) + y );
            }
            else
            {
                SetSourceViewport( code, y: y );
            }
        }
        if ( location.BlockIndex is { } block && Views[ side ].TryGetDesignBlock( ( path, block ), out var target ) && target.GetVisualAncestors().OfType<ScrollViewer>().FirstOrDefault() is { } scroll && scroll.Content is Control surface )
        {
            scroll.Offset = new( scroll.Offset.X, ( target.TranslatePoint( default, surface )?.Y ?? 0 ) + fraction * target.Bounds.Height );
            if ( selection )
            {
                var display = target as SelectableTextBlock ?? ( target as Grid )?.Children.OfType<SelectableTextBlock>().FirstOrDefault();
                if ( display is not null )
                {
                    display.SelectionStart = display.SelectionEnd = location.TextOffset;
                }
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
        _commandRouter.Register( [ "sync-books", "sync-pdf-original", "sync-pdf-revision", "sync-all" ], id =>
        {
            SelectSyncGroup( SyncGroups.Single( g => g.Id == id ).Group );
        } );
        _commandRouter.Register( "sync-locked", () => SetSyncMode( SynchronizationMode.Locked ) );
        _commandRouter.Register( "sync-manual", () => SetSyncMode( SynchronizationMode.Manual ) );
        _commandRouter.Register( "sync-now", () => StartSynchronization( true ) );
    }
}
