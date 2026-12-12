using static Vipl.BookProof.Core.WorkspaceDockingState;
using Avalonia.Input;
using Avalonia.Threading;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    internal DockWorkspace? ToolDock { get; private set; }
    internal Task FloatingToolCommandTask { get; private set; } = Task.CompletedTask;

    private TabControl? _rightDockTabs;
    private bool _dockBottomCollapsed;
    private NavigatorTool _lastNavigatorTool;
    private BottomTool _lastBottomTool;

    private static string ToolTitle( string id ) => id switch
    {
        ChangesPane => UiText.Changes,
        BookPane => UiText.Contents,
        InspectorPane => UiText.Inspector,
        CorrectionPane => UiText.Correction,
        ValidationPane => UiText.Validation,
        FindPane => UiText.FindInEPUB,
        PdfAlignmentPane => UiText.PDFAlignment,
        "styles" => UiText.Styles,
        "issues" => UiText.RibbonIssues,
        "bookmarks" => UiText.RibbonBookmarks,
        AnnotationsPane => UiText.RibbonAnnotations,
        "source" => UiText.RibbonSourceEditor,
        "dictionaries" => UiText.RibbonDictionaries,
        "history" => UiText.History,
        NotesPane => UiText.RibbonNotes,
        PublicationPane => UiText.RibbonPublication,
        AutomationPane => UiText.AutomationPanel,
        _ => id
    };

    private void InitializeToolDocking()
    {
        var right = _rightDockTabs = new TabControl
        {
            Classes = { StudioClasses.ToolTabs }
        };
        ToolDock = new DockWorkspace( this,
            Body,
            new Dictionary<DockRegion, TabControl>
        {
            {
                DockRegion.Left,
                _navigation.Tabs
            },
            {
                DockRegion.Right,
                right
            },
            {
                DockRegion.Bottom,
                _document.Tools
            }
        },
            DockPanes( right ) )
        {
            CanModifyLayout = () => !_closed && !FileWriteInProgress && !_closingDocument.Suppressed
        };
        _lastNavigatorTool = WorkspaceTabs.DefaultNavigator( State.Mode );
        _lastBottomTool = WorkspaceTabs.DefaultBottom( State.Mode );
        ToolDock.Show( WorkspaceTabs.PaneId( _lastNavigatorTool ), false );
        ToolDock.Show( InspectorPane, false );
        ToolDock.Show( WorkspaceTabs.PaneId( _lastBottomTool ), false );
        ToolDock.LayoutChanged += UpdateDockRegions;
        foreach ( var region in new[] { _navigation.Tabs, right, _document.Tools } )
        {
            region.SelectionChanged += ( _, _ ) => UpdatePanelToggles();
        }
        ToolDock.LayoutChanging += BeginDockReadingScope;
        ToolDock.LayoutMutationCompleted += EndDockReadingScope;
        ToolDock.PinChanged += ( id, _ ) => RememberDockPins( id );
        ToolDock.FloatingKeyDown += ( _, e ) => Events.Start( () => ExecuteFloatingShortcutAsync( e ) );
        UpdateDockRegions();
        StartDockScreenTracking();
    }

    /// <summary>Navigator and bottom tool tabs keep their pane IDs; the Inspector moves into its own right-hand tab.</summary>
    private ( string Id, string Title, TabItem Tab, DockRegion Region )[] DockPanes( TabControl right )
    {
        var navTabs = _navigation.Tabs.Items.OfType<TabItem>().ToArray();
        var bottomTabs = _document.Tools.Items.OfType<TabItem>().ToArray();
        var inspectorContent = InspectorHost.Content;
        InspectorHost.Content = null;
        var inspector = new TabItem
        {
            Header = UiText.Inspector,
            Content = inspectorContent
        };
        InspectorHost.Content = Surface( DockRegionFrame( DockRegion.Right, right ) );
        right.Items.Add( inspector );
        return [ .. navTabs.Select( tab => Pane( tab, DockRegion.Left ) ),
            ( InspectorPane, UiText.Inspector, inspector, DockRegion.Right ),
            .. bottomTabs.Select( tab => Pane( tab, DockRegion.Bottom ) ),
            .. _ribbonToolPanes ];

        static ( string Id, string Title, TabItem Tab, DockRegion Region ) Pane( TabItem tab, DockRegion region )
        {
            var id = ( string ) tab.Tag!;
            return ( id, ToolTitle( id ), tab, region );
        }
    }

    /// <summary>A region counts as pinned while any of its panes is pinned; pinning the Inspector also shows it.</summary>
    private void RememberDockPins( string id )
    {
        var region = ToolDock!.RegionFor( id );
        var pinned = ToolDock.PaneIds.Any( pane => ToolDock.RegionFor( pane ) == region && ToolDock.IsPinned( pane ) );
        switch ( region )
        {
            case DockRegion.Left:
                State.NavigatorPinned = pinned;
                break;
            case DockRegion.Right:
                State.InspectorPinned = pinned;
                if ( pinned )
                {
                    State.InspectorHidden = false;
                }

                break;
            case DockRegion.Bottom:
            default:
                break;
        }
        UpdateDockRegions();
    }

    /// <summary>Command shortcuts keep working while a floating tool window has keyboard focus.</summary>
    private async Task ExecuteFloatingShortcutAsync( KeyEventArgs e )
    {
        if ( e.Handled || e.KeyModifiers.HasFlag( KeyModifiers.Alt ) || !ShortcutConvention.Current.IsCommand( e.KeyModifiers ) )
            return;
        var id = CommandRouter.Shortcut( e );
        if ( id is null )
            return;
        e.Handled = true;
        FloatingToolCommandTask = ExecuteAsync( id );
        await FloatingToolCommandTask;
    }

    private bool ToolPaneSelected( string id ) => ToolDock?.IsSelected( id ) ?? ( id == FindPane && SelectedPane( _document.Tools ) == FindPane );

    private void SelectNavigatorTool( NavigatorTool tool ) => SelectToolPane( WorkspaceTabs.PaneId( tool ), false );

    private void SelectBottomTool( BottomTool tool ) => SelectToolPane( WorkspaceTabs.PaneId( tool ), false );

    private void SelectToolPane( string id, bool activate = true )
    {
        if ( ToolDock is null )
        {
            SelectTab( WorkspaceTabs.NavigatorFor( id ) is null ? _document.Tools : _navigation.Tabs, id );

            return;
        }
        using var mutation = ToolDock.BeginLayoutChange();
        ToolDock.Show( id, activate );
        var region = ToolDock.RegionFor( id );
        if ( activate && !ToolDock.IsFloating( id ) )
        {
            switch ( region )
            {
                case DockRegion.Left:
                    State.NavigatorPinned = true;
                    break;
                case DockRegion.Right:
                    State.InspectorHidden = false;
                    State.InspectorPinned = true;
                    break;
                case DockRegion.Bottom:
                    ShowBottomTools();
                    break;
                default:
                    throw new System.Diagnostics.UnreachableException();
            }
        }
        UpdateDockRegions();
    }

    private void UpdateDockRegions()
    {
        if ( ToolDock is null || _restoringDockLayout.Suppressed )
            return;
        UpdateDockHeaders();
        var selected = ToolDock.LastSelectedId;
        if ( WorkspaceTabs.NavigatorFor( selected ) is { } navigator )
        {
            _lastNavigatorTool = navigator;
        }

        if ( WorkspaceTabs.BottomFor( selected ) is { } bottom )
        {
            _lastBottomTool = bottom;
        }

        // A region with one panel is named by its header alone.
        _navigation.Tabs.Classes.Set( StudioClasses.InspectorOnlyDock, ToolDock.Count( DockRegion.Left ) == 1 );
        _rightDockTabs?.Classes.Set( StudioClasses.InspectorOnlyDock,
            ToolDock.Count( DockRegion.Right ) == 1 && ToolDock.RegionFor( InspectorPane ) == DockRegion.Right && !ToolDock.IsHidden( "inspector" ) && !ToolDock.IsFloating( "inspector" ) );
        var document = ( Grid ) DocumentHost.Content!;
        var hasBottom = ToolDock.Count( DockRegion.Bottom ) > 0;
        switch ( hasBottom )
        {
            case false when BottomHost.IsVisible:
                _dockBottomCollapsed = true;
                BottomHost.IsVisible = false;
                document.RowDefinitions[ DocumentToolRow ].Height = new( 0 );
                document.RowDefinitions[ DocumentToolDividerRow ].Height = new( 0 );
                break;
            case true when _dockBottomCollapsed:
                _dockBottomCollapsed = false;
                ShowBottomTools();
                break;
        }
        foreach ( var id in ToolDock.PaneIds )
        {
            if ( ToolDock.FloatingWindow( id ) is { } window )
            {
                window.IsEnabled = !FileWriteInProgress;
            }
        }

        ApplyResponsiveWorkspace();
        CaptureToolDockState();
        if ( !_rendering.Suppressed && !_closed && ToolPaneSelected( FindPane ) )
        {
            QueueFind();
        }
    }

    internal async Task ChangeToolDockAsync( string action, string id )
    {
        if ( ToolDock is null || FileWriteInProgress )
            return;
        if ( id == CorrectionPane && action != "hide" && State.Mode != WorkMode.Compare )
        {
            SetWorkMode( WorkMode.Compare );
            await RefreshAfterStructureChangeAsync();
        }
        CaptureWorkspaceReading();
        switch ( action )
        {
            case "left":
                ToolDock.Dock( id, DockRegion.Left );
                break;
            case "right":
                ToolDock.Dock( id, DockRegion.Right );
                break;
            case "bottom":
                ToolDock.Dock( id, DockRegion.Bottom );
                break;
            case "float":
                ToolDock.Float( id );
                break;
            case "hide":
                ToolDock.Hide( id );
                break;
            case "pin":
                ToolDock.Pin( id, !ToolDock.IsPinned( id ) );
                break;
            case "show":
                SelectToolPane( id );
                break;
        }
        if ( id == InspectorPane && action == "hide" && ToolDock.RegionFor( id ) == DockRegion.Right && ToolDock.Count( DockRegion.Right ) == 0 )
        {
            State.InspectorHidden = true;
            State.InspectorPinned = false;
        }
        UpdateDockRegions();
        GlobalStatus.Text = UiText.Format( UiText.Panel, id, action );
    }

    private const string ToolActionPrefix = "tool:";

    private static ( string Id, string Label, string Icon )[] ToolActions() => [
        ( "show", UiText.Show, Icon: "panels" ),
        ( "left", UiText.DockLeft, Icon: "dock" ),
        ( "right", UiText.DockRight, Icon: "dock" ),
        ( "bottom", UiText.DockBottom, Icon: "dock" ),
        ( "float", UiText.Float, Icon: "float" ),
        ( "pin", UiText.Pin, Icon: "pin" ),
        ( "hide", UiText.Hide, Icon: "close" )
    ];

    private IEnumerable<CommandDefinition> ToolDockCommandDefinitions() =>
        from id in ToolDock?.PaneIds ?? []
        from action in ToolActions()
        select new CommandDefinition( $"{ToolActionPrefix}{action.Id}:{id}",
            UiText.Format( UiText.ToolPanelAction, action.Label, ToolTitle( id ).ToLower( System.Globalization.CultureInfo.CurrentUICulture ) ),
            UiText.Panels,
            Icon: action.Icon );

    private void OpenToolDockOptions()
    {
        if ( ToolDock is null )
            return;
        var menu = new ContextMenu();
        foreach ( var id in ToolDock.PaneIds )
        {
            var parent = new MenuItem
            {
                Header = ToolTitle( id )
            };
            foreach ( var ( action, label, icon ) in ToolActions() )
            {
                var item = new MenuItem
                {
                    Header = action == "pin" && ToolDock.IsPinned( id ) ? UiText.Unpin : label,
                    Icon = Glyph( icon )
                };
                item.Click += ( _, _ ) => Events.Start( () => ChangeToolDockAsync( action, id ) );
                parent.Items.Add( item );
            }
            menu.Items.Add( parent );
        }
        // The ribbon places Tool docking in a menu, so the command search can run it with no button to open at (#604).
        var anchor = ( Control? ) Commands[ "tool-docking" ].OfType<Button>().FirstOrDefault( button => TopLevel.GetTopLevel( button ) is not null ) ?? GlobalStatus;

        anchor.ContextMenu = menu;
        menu.Open( anchor );
    }

    private readonly SuppressionScope _restoringDockLayout = new();

    /// <summary>The reading restore a dock drag holds open from its start until its regions settle.</summary>
    private IDisposable? _dockReading;

    private DispatcherTimer? _dockScreenTimer;
    private string? _dockScreenSignature;

    private void BeginDockReadingScope()
    {
        if ( _dockReading is not null || _rendering.Suppressed || _restoringDockLayout.Suppressed || _restoringToolLayout.Suppressed || _closed )
            return;
        CaptureWorkspaceReading();
        _dockReading = _restoringLocations.Enter();
    }

    private void EndDockReadingScope()
    {
        if ( _dockReading is null )
            return;
        try
        {
            UpdateDockRegions();
            RestoreWorkspaceReading();
        }
        finally
        {
            _dockReading.Dispose();
            _dockReading = null;
        }
    }

    private void CaptureToolDockState()
    {
        CaptureFloatingDocumentBounds();
        if ( ToolDock is not null && !_restoringDockLayout.Suppressed && !_restoringToolLayout.Suppressed )
        {
            State.Docking = ToolDock.CaptureProjectState();
        }
    }

    private void RestoreToolDockState( WorkspaceDockingState? saved )
    {
        if ( ToolDock is null )
            return;
        using ( _restoringDockLayout.Enter() )
        {
            ToolDock.RestoreProjectState( saved );
        }
        UpdateDockRegions();
    }

    private void RestoreDockReading()
    {
        using ( _restoringLocations.Enter() )
        {
            RestoreWorkspaceReading();
        }
    }

    private void StartDockScreenTracking()
    {
        _dockScreenTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds( Options.Timing.DockScreenPollMilliseconds )
        };
        _dockScreenTimer.Tick += ( _, _ ) =>
        {
            if ( _closed || FileWriteInProgress || ToolDock is null )
                return;
            var signature = string.Join( "|", Screens.All.Select( screen => screen.WorkingArea + ":" + screen.Scaling ) );
            if ( signature == _dockScreenSignature )
                return;
            _dockScreenSignature = signature;
            ToolDock.EnsureFloatingReachable();
            CaptureToolDockState();
        };
        _dockScreenTimer.Start();
        Closed += ( _, _ ) => _dockScreenTimer.Stop();
    }

    /// <summary>Height of the divider between the document panes and the bottom tools.</summary>
    private const double BottomDividerHeight = 5;

    private static void ShowBottomDivider( Grid editor, bool visible )
    {
        editor.RowDefinitions[ DocumentToolDividerRow ].Height = new( visible ? BottomDividerHeight : 0 );
        foreach ( var splitter in editor.Children.OfType<GridSplitter>().Where( splitter => Grid.GetRow( splitter ) == DocumentToolDividerRow ) )
        {
            splitter.IsVisible = visible;
        }
    }

    private readonly SuppressionScope _restoringToolLayout = new();

    /// <summary>The tool layout to return to while the editor is maximized; null when it is not.</summary>
    private WorkspaceToolLayout? _layoutBeforeMaximize;

    internal bool EditorMaximized => _layoutBeforeMaximize is not null;

    /// <summary>
    /// Gives the whole workspace to the document panes and, on the second use, restores exactly the tool layout that was
    /// there before. No tab is closed and no document, draft or selection changes.
    /// </summary>
    private void ToggleEditorMaximized()
    {
        if ( _layoutBeforeMaximize is { } previous )
        {
            _layoutBeforeMaximize = null;
            using ( _restoringToolLayout.Enter() )
            {
                ApplyToolLayout( previous );
            }
            ApplyResponsiveWorkspace();
            return;
        }

        using ( _restoringToolLayout.Enter() )
        {
            _layoutBeforeMaximize = CaptureToolLayout();
        }
        var editor = ( Grid ) DocumentHost.Content!;
        BottomHost.IsVisible = false;
        editor.RowDefinitions[ DocumentToolRow ].Height = new( 0 );
        ShowBottomDivider( editor, false );
        ApplyResponsiveWorkspace();
    }

    private WorkspaceToolLayout CaptureToolLayout()
    {
        var editor = ( Grid ) DocumentHost.Content!;
        var result = WorkspaceToolLayout.Normalize( new()
        {
            NavigatorWidth = Width( 0, _navigatorPanelWidth, WorkspaceToolLayout.DefaultNavigatorWidth ),
            InspectorWidth = Width( 4, _inspectorPanelWidth, WorkspaceToolLayout.DefaultInspectorWidth ),
            BottomHeight = editor.RowDefinitions[ DocumentToolRow ].Height.Value > 0 ? editor.RowDefinitions[ DocumentToolRow ].Height.Value : State.ToolLayout?.BottomHeight ?? WorkspaceToolLayout.DefaultBottomHeight,
            BottomVisible = BottomHost.IsVisible,
            NavigatorTab = ToolDock is null ? WorkspaceTabs.NavigatorFor( SelectedPane( _navigation.Tabs ) ) ?? _lastNavigatorTool : _lastNavigatorTool,
            InspectorTab = SelectedTab( _inspector.Tabs, InspectorTab.Text ),
            ToolTab = ToolDock is null ? WorkspaceTabs.BottomFor( SelectedPane( _document.Tools ) ) ?? _lastBottomTool : _lastBottomTool
        } );
        if ( !_restoringToolLayout.Suppressed && _layoutBeforeMaximize is null )
        {
            State.ToolLayout = result;
        }

        return result;
        double Width( int column, GridLength remembered, double fallback ) => Body.ColumnDefinitions[ column ].Width.Value > 0 ? Body.ColumnDefinitions[ column ].Width.Value : remembered.IsAbsolute ? remembered.Value : fallback;
    }

    private void ApplyToolLayout( WorkspaceToolLayout? saved )
    {
        var tools = WorkspaceToolLayout.Normalize( saved ?? new()
        {
            NavigatorTab = WorkspaceTabs.DefaultNavigator( State.Mode ),
            ToolTab = WorkspaceTabs.DefaultBottom( State.Mode )
        } );
        State.ToolLayout = tools;
        _navigatorPanelWidth = new( tools.NavigatorWidth );
        _inspectorPanelWidth = new( tools.InspectorWidth );
        Body.ColumnDefinitions[ 0 ].Width = _navigatorPanelWidth;
        Body.ColumnDefinitions[ 4 ].Width = _inspectorPanelWidth;
        SelectNavigatorTool( tools.NavigatorTab );
        SelectTab( _inspector.Tabs, tools.InspectorTab );
        SelectBottomTool( WorkspaceTabs.Available( tools.ToolTab, State.Mode ) );
        var editor = ( Grid ) DocumentHost.Content!;
        BottomHost.IsVisible = tools.BottomVisible;
        editor.RowDefinitions[ DocumentToolRow ].Height = new( tools.BottomVisible ? tools.BottomHeight : 0 );
        ShowBottomDivider( editor, tools.BottomVisible );

        ApplyResponsiveWorkspace();
        UpdateLayout();
    }

    private void EnsureBottomToolSpace( string pane, string minimumHeight )
    {
        if ( ToolDock is not null && ( ToolDock.IsFloating( pane ) || ToolDock.RegionFor( pane ) != DockRegion.Bottom ) )
            return;

        var height = StudioLayout.Number( minimumHeight, this );
        if ( DocumentHost.Content is Grid document && document.RowDefinitions[ DocumentToolRow ].Height.Value < height )
        {
            document.RowDefinitions[ DocumentToolRow ].Height = new( height );
        }
    }

    private void ShowBottomTools()
    {
        var editor = ( Grid ) DocumentHost.Content!;
        BottomHost.IsVisible = true;
        if ( editor.RowDefinitions[ DocumentToolRow ].Height.Value < WorkspaceToolLayout.MinimumBottomHeight )
        {
            editor.RowDefinitions[ DocumentToolRow ].Height = new( State.ToolLayout?.BottomHeight ?? WorkspaceToolLayout.DefaultBottomHeight );
        }

        ShowBottomDivider( editor, true );
    }

    private string? WorkspaceLayoutUnavailable( string command ) => command switch
    {
        "layout-edit" => Session.Project.After is null ? UiText.OpenARevisionEPUBForTheEditLayout : null,
        "layout-pdf" => Session.Project.Before is null || Session.Project.After is null || Session.Project.PdfContent.IsDefault ? UiText.OpenOriginalRevisionAndPDFSourcesForThePDF : null,
        "layout-compare" or "layout-save" => Session.Project.Before is null && Session.Project.After is null ? UiText.OpenABookSourceBeforeUsingOrSavingA : null,
        _ => null
    };

    private WorkspaceLayoutPreset CaptureLayoutPreset()
    {
        var preset = new WorkspaceLayoutPreset
        {
            Docking = ToolDock?.CaptureProjectState(),
            NavigatorPinned = State.NavigatorPinned,
            InspectorPinned = State.InspectorPinned,
            InspectorHidden = State.InspectorHidden,
            RibbonCollapsed = State.RibbonCollapsed,
            RibbonTab = SelectedRibbonTab,
            TwoWayWeights = [ .. State.SourcePaneWeights( 2 ) ],
            ThreeWayWeights = [ .. State.SourcePaneWeights( 3 ) ],
            Tools = CaptureToolLayout()
        };
        foreach ( var side in Enum.GetValues<BookSide>() )
        {
            if ( CurrentSourceView( side ) is var ( _, _, view ) )
            {
                preset.Sources[ side ] = new()
                {
                    Editor = view.Editor ?? EditorView.Design,
                    Stacked = State.StackedSplits.GetValueOrDefault( side ),
                    SplitRatio = view.SplitRatio
                };
            }
        }

        return WorkspaceLayouts.Normalize( preset, WorkspaceLayouts.Current( State ) );
    }

    private async Task ChangeWorkspaceLayoutAsync( string command )
    {
        if ( Refused( WorkspaceLayoutUnavailable( command ) ) )
            return;
        if ( command == EditingLayout )
        {
            RememberEditingArrangement( EditingLayout );
        }

        CaptureWorkspaceReading();
        CancelSynchronization();
        ActiveSourceCompletion?.Close();
        var current = WorkspaceLayouts.Current( State );
        if ( command == "layout-save" )
        {
            State.LayoutPresets[ current ] = CaptureLayoutPreset();
            Session.Touch();
            GlobalStatus.Text = UiText.Format( UiText.LayoutStoredInThisProjectSaveProjectToPersist, LayoutTitle( current ) );
            return;
        }
        var kind = LayoutTarget( command, current );
        var custom = command != "layout-reset" && State.LayoutPresets.TryGetValue( kind, out _ );
        var preset = custom ? WorkspaceLayouts.Normalize( State.LayoutPresets[ kind ], kind ) : WorkspaceLayouts.Default( kind );
        await ApplyLayoutPresetAsync( kind, preset );
        GlobalStatus.Text = command == "layout-reset" ? UiText.Format( UiText.DefaultLayoutRestoredSavedSlotsRetained, LayoutTitle( kind ) ) : UiText.Format( UiText.LayoutLoadedDraftsAndReadingPositionsRetained, LayoutTitle( kind ), custom ? UiText.SavedLayoutSuffix : UiText.DefaultLayoutSuffix );
    }

    /// <summary>Arranges the workspace as a preset describes: panels, source views, tool sizes, docking and the ribbon.</summary>
    private async Task ApplyLayoutPresetAsync( WorkspaceLayoutKind kind, WorkspaceLayoutPreset preset )
    {
        using ( _restoringToolLayout.Enter() )
        {
            ApplyLayoutPanels( kind, preset );
            ApplyLayoutSources( preset );
            _focusRestoredDocument = true;
            await RefreshAfterDraftEditAsync();
            ApplyToolLayout( preset.Tools );
            ToolDock?.RestoreProjectSelections( preset.Docking );
            RestoreDockReading();
            SelectRibbonTab( preset.RibbonTab );
            SetRibbonCollapsed( preset.RibbonCollapsed );
        }
    }

    /// <summary>The layout a command opens; resetting a layout whose books or scan are missing falls back to Compare.</summary>
    private WorkspaceLayoutKind LayoutTarget( string command, WorkspaceLayoutKind current )
    {
        var kind = command switch
        {
            "layout-edit" => WorkspaceLayoutKind.Edit,
            "layout-pdf" => WorkspaceLayoutKind.PdfCompare,
            "layout-compare" => WorkspaceLayoutKind.Compare,
            _ => current
        };
        if ( command != "layout-reset" )
            return kind;
        return kind == WorkspaceLayoutKind.Edit && Session.Project.After is null || kind == WorkspaceLayoutKind.PdfCompare && WorkspaceLayoutUnavailable( "layout-pdf" ) is not null ? WorkspaceLayoutKind.Compare : kind;
    }

    /// <summary>Applies the preset's work mode, pins, Inspector visibility, pane weights and docking.</summary>
    private void ApplyLayoutPanels( WorkspaceLayoutKind kind, WorkspaceLayoutPreset preset )
    {
        PdfFocused = false;
        State.ThreeWay = kind == WorkspaceLayoutKind.PdfCompare;
        SetWorkMode( kind == WorkspaceLayoutKind.Edit ? WorkMode.Edit : WorkMode.Compare );
        State.NavigatorPinned = preset.NavigatorPinned;
        State.InspectorPinned = preset.InspectorPinned;
        State.InspectorHidden = preset.InspectorHidden;
        State.TwoWayPaneWeights = [ .. preset.TwoWayWeights ];
        State.ThreeWayPaneWeights = [ .. preset.ThreeWayWeights ];
        RestoreToolDockState( preset.Docking );
    }

    /// <summary>The loaded book of a side, its current resource and that resource's view state.</summary>
    private ( Book Book, string Path, DocumentViewState View )? CurrentSourceView( BookSide side ) =>
        Session.BookFor( side ) is { } book && State.PeekResourceFor( side, book ) is { } path ? ( book, path, State.ViewFor( side, path ) ) : null;

    /// <summary>Applies each source's editor and split geometry to its current resource; resources without a document open in Code.</summary>
    private void ApplyLayoutSources( WorkspaceLayoutPreset preset )
    {
        foreach ( var ( side, source ) in preset.Sources )
        {
            if ( CurrentSourceView( side ) is not var ( book, path, view ) )
                continue;
            view.Editor = book.FindDocument( path ) is not null ? source.Editor : EditorView.Code;
            view.SplitRatio = source.SplitRatio;
            State.StackedSplits[ side ] = source.Stacked;
        }

        if ( State.ActivePath is { } active )
        {
            State.Editor = State.ViewFor( State.ActiveSide, active ).Editor ?? EditorView.Design;
        }
    }

    private static string LayoutTitle( WorkspaceLayoutKind kind ) => kind switch
    {
        WorkspaceLayoutKind.Edit => UiText.Edit,
        WorkspaceLayoutKind.PdfCompare => UiText.PdfThreeWayLayout,
        _ => UiText.Compare
    };

    private GridLength _navigatorPanelWidth, _inspectorPanelWidth;

    private void ApplyResponsiveWorkspace()
    {
        var width = ClientSize.Width > 0 ? ClientSize.Width : Width;
        // Narrow windows keep the ribbon tabs and the book title on the top row by dropping the application name and the search label.
        var compactChrome = width < StudioLayout.Number( "Title.CompactBelow" );
        foreach ( var action in _compactingActions )
        {
            action.Classes.Set( StudioClasses.Compact, compactChrome );
        }

        var phoneChrome = width < StudioLayout.Number( "Title.SecondaryQuickAccessBelow", this );
        foreach ( var action in _secondaryQuickAccess )
        {
            action.IsVisible = !phoneChrome;
        }

        // The book and save state stay in the document tab, the source header and the status bar.
        _ribbon.DocumentTitle.IsVisible = !phoneChrome;

        FitRibbonHeader();
        ArrangeGlobalStatus( width );
        var triple = State is { Mode: WorkMode.Compare, ThreeWay: true };
        var hideNavigator = _layoutBeforeMaximize is not null || ToolDock?.Count( DockRegion.Left ) == 0 || width < StudioLayout.Number( "Shell.NavigatorHideBelow" ) && !State.NavigatorPinned;
        var hideInspector = _layoutBeforeMaximize is not null || ToolDock?.Count( DockRegion.Right ) == 0 || State.InspectorHidden || ( width < StudioLayout.Number( "Shell.InspectorHideBelow" ) || triple ) && !State.InspectorPinned;
        var hideBottom = false;
        if ( StudioLayout.Metric<bool>( "Shell.SingleToolPanel", this ) )
        {
            ( hideNavigator, hideInspector, hideBottom ) = OneToolPanel( hideNavigator, hideInspector );
        }

        SuppressBottomTools( hideBottom );
        ConstrainPanelWidths( width, hideNavigator, hideInspector );
        ApplyPanel( LeftHost, 0, 1, hideNavigator, ref _navigatorPanelWidth );
        ApplyPanel( InspectorHost, 4, 3, hideInspector, ref _inspectorPanelWidth );
        UpdatePanelToggles();
    }

    /// <summary>
    /// Issue #573: a phone shows one tool panel at a time. The region of the most recently selected panel keeps its place;
    /// without one, the navigator comes before the inspector and both before the bottom tools.
    /// </summary>
    private ( bool HideNavigator, bool HideInspector, bool HideBottom ) OneToolPanel( bool hideNavigator, bool hideInspector )
    {
        var bottomShown = BottomHost.IsVisible && ToolDock?.Count( DockRegion.Bottom ) != 0;
        var preferred = ToolDock?.LastSelectedId is { } selected && !ToolDock.IsFloating( selected ) ? ToolDock.RegionFor( selected ) : ( DockRegion? ) null;
        var shown = preferred switch
        {
            DockRegion.Left when !hideNavigator => DockRegion.Left,
            DockRegion.Right when !hideInspector => DockRegion.Right,
            DockRegion.Bottom when bottomShown => DockRegion.Bottom,
            _ => !hideNavigator ? DockRegion.Left : !hideInspector ? DockRegion.Right : DockRegion.Bottom
        };
        return ( shown != DockRegion.Left, shown != DockRegion.Right, shown != DockRegion.Bottom );
    }

    /// <summary>
    /// Folds the bottom tools away without changing whether they are open or how tall they are, so that the saved tool
    /// layout and the other form factors keep them as the reader left them.
    /// </summary>
    private void SuppressBottomTools( bool suppress )
    {
        if ( DocumentHost.Content is not Grid editor )
            return;
        var limit = suppress ? 0 : double.PositiveInfinity;
        editor.RowDefinitions[ DocumentToolRow ].MaxHeight = limit;
        editor.RowDefinitions[ DocumentToolDividerRow ].MaxHeight = limit;
    }

    private void ConstrainPanelWidths( double width, bool hideNavigator, bool hideInspector )
    {
        var left = hideNavigator ? 0 : Body.ColumnDefinitions[ 0 ].Width.Value > 0 ? Body.ColumnDefinitions[ 0 ].Width.Value : _navigatorPanelWidth.Value;
        var right = hideInspector ? 0 : Body.ColumnDefinitions[ 4 ].Width.Value > 0 ? Body.ColumnDefinitions[ 4 ].Width.Value : _inspectorPanelWidth.Value;
        var leftMinimum = StudioLayout.Number( "Shell.NavigatorMinimum" );
        var rightMinimum = StudioLayout.Number( "Shell.InspectorMinimum" );
        var minimumBudget = leftMinimum + rightMinimum;
        var budget = Math.Max( minimumBudget, width - StudioLayout.Number( "Shell.MinimumDocumentWidth" ) );
        if ( left + right <= budget )
            return;
        var minimum = ( left > 0 ? leftMinimum : 0 ) + ( right > 0 ? rightMinimum : 0 );
        var extra = Math.Max( 0, budget - minimum );
        var requested = Math.Max( 0, left - leftMinimum ) + Math.Max( 0, right - rightMinimum );
        if ( left > 0 )
        {
            _navigatorPanelWidth = new( Fit( left, leftMinimum ) );
            Body.ColumnDefinitions[ 0 ].Width = _navigatorPanelWidth;
        }
        if ( !( right > 0 ) )
            return;
        _inspectorPanelWidth = new( Fit( right, rightMinimum ) );
        Body.ColumnDefinitions[ 4 ].Width = _inspectorPanelWidth;

        return;

        double Fit( double value, double min ) => min + ( requested > 0 ? extra * Math.Max( 0, value - min ) / requested : 0 );
    }

    private void ApplyPanel( Control panel, int column, int gutter, bool hide, ref GridLength remembered )
    {
        var definition = Body.ColumnDefinitions[ column ];
        switch ( hide )
        {
            case true when definition.Width.Value > 0:
                remembered = definition.Width;
                definition.Width = new( 0 );
                break;
            case false when definition.Width.Value == 0:
                definition.Width = remembered;
                break;
        }

        panel.IsVisible = !hide && definition.Width.Value > 0;
        Body.ColumnDefinitions[ gutter ].Width = new( panel.IsVisible ? StudioLayout.Number( "Shell.Divider" ) : 0 );
        foreach ( var divider in Body.Children.OfType<GridSplitter>().Where( s => Grid.GetColumn( s ) == gutter ) )
        {
            divider.IsVisible = panel.IsVisible;
        }
    }

    private void RestoreAutomaticPanels()
    {
        State.NavigatorPinned = State.InspectorPinned = State.InspectorHidden = false;
        ApplyResponsiveWorkspace();
        GlobalStatus.Text = UiText.AutomaticPanelLayoutRestoredUsePanelsOrSearchCommands;
    }

    private void RegisterWorkspaceCommands()
    {
        RegisterLayoutAndAppearanceCommands();
        RegisterWorkModeCommands();
        StudioWorkspaces.Register( _commandRouter, SwitchWorkspaceAsync, WorkspaceUnavailable );
        RegisterCustomWorkspaces();
        RegisterReferenceSources();
        RegisterDocumentTabCommands();
        RegisterPanelCommands();
    }

    private void RegisterLayoutAndAppearanceCommands()
    {
        _commandRouter.Register( [ "layout-edit", "layout-compare", "layout-pdf", "layout-save", "layout-reset" ], ChangeWorkspaceLayoutAsync, WorkspaceLayoutUnavailable );
        _commandRouter.Register( [ .. StudioThemes.Choices.Select( choice => choice.Command ) ],
            id =>
        {
            var theme = StudioThemes.Choices.Single( choice => choice.Command == id ).Preference;
            Appearance.Choose( theme );
            ShowChoiceValues();
            Announcer.Announce( AnnouncementTopic.Appearance, UiText.Format( UiText.AppearanceLocalProcessing, UiText.Caption( theme ) ) );
        } );
        RegisterInterfaceLanguageCommands();
        _commandRouter.Register( "paper-theme", async () =>
        {
            State.DarkPaper = !State.DarkPaper;
            await RefreshAfterStructureChangeAsync();
            GlobalStatus.Text = State.DarkPaper ? UiText.DarkDocumentPaper : UiText.LightDocumentPaper;
        } );
    }

    /// <summary>Edit, two-way and three-way Compare; choosing a comparison layout always enters Compare.</summary>
    private void RegisterWorkModeCommands()
    {
        _commandRouter.Register( "three-way", () => SwitchWorkModeAsync( WorkMode.Compare, threeWay: true ) );
        _commandRouter.Register( "two-way", () => SwitchWorkModeAsync( WorkMode.Compare, threeWay: false ) );
        _commandRouter.Register( "mode-edit", () => SwitchWorkModeAsync( WorkMode.Edit ), RevisionUnavailable );
        _commandRouter.Register( "mode-compare", StartComparisonAsync );
    }

    /// <summary>
    /// Starts the comparison workspace. A revision with nothing to compare it with first asks for the original; a
    /// cancelled choice leaves the editing workspace, its drafts and its history as they were.
    /// </summary>
    private async Task StartComparisonAsync()
    {
        if ( await ComparisonSourcesReadyAsync() )
        {
            await SwitchWorkModeAsync( WorkMode.Compare );
        }
    }

    /// <summary>Whether there is something to compare the revision with, after asking for the original when there is not.</summary>
    private async Task<bool> ComparisonSourcesReadyAsync()
    {
        if ( Session.Project.After is null || Session.Project.Before is not null || !Session.Project.PdfContent.IsDefault )
            return true;
        await ChooseBookSourceAsync( BookSide.Original );
        if ( _closed )
            return false;
        if ( Session.Project.Before is not null )
            return true;
        GlobalStatus.Text = UiText.ComparisonNeedsAnOriginal;
        return false;
    }

    private async Task SwitchWorkModeAsync( WorkMode mode, bool? threeWay = null )
    {
        if ( threeWay is { } columns )
        {
            // Two-way and three-way name whole comparisons: both show the original again.
            State.ThreeWay = columns;
            State.OriginalReferenceHidden = false;
        }

        SetWorkMode( mode );
        await RefreshAfterStructureChangeAsync();
    }

    private void RegisterDocumentTabCommands()
    {
        _commandRouter.Register( [ "previous-document-tab", "next-document-tab" ],
            id => SelectAdjacentDocumentTabAsync( id == "previous-document-tab" ? - 1 : 1 ),
            _ => DocumentTabs.ItemCount > 1 ? null : UiText.OpenAnotherDocumentToSwitchTabs );
        _commandRouter.Register( [ "move-tab-left", "move-tab-right" ],
            async id =>
        {
            if ( !PdfFocused && State.ActivePath is { } moving )
            {
                await MoveDocumentTabAsync( new( State.ActiveSide, moving ), id == "move-tab-left" ? - 1 : 1 );
            }
        },
            _ => HasActiveBookTab ? null : UiText.SelectAnOpenBookDocumentToReorder );
        _commandRouter.Register( "close-document",
            async () =>
        {
            if ( !PdfFocused && State.ActivePath is { } closing )
            {
                await CloseDocumentTabAsync( new( State.ActiveSide, closing ) );
            }
        },
            () => HasActiveBookTab ? null : UiText.SelectAnOpenBookDocumentToClose );
    }

    /// <summary>Ribbon collapse, automatic and docked panels, source dividers, the outline and the tool and focus command families.</summary>
    private void RegisterPanelCommands()
    {
        _commandRouter.Register( "collapse-ribbon", () => SetRibbonCollapsed( !State.RibbonCollapsed ) );
        _commandRouter.Register( "auto-panels", RestoreAutomaticPanels );
        _commandRouter.Register( "tool-docking", OpenToolDockOptions );
        _commandRouter.Register( "hide-inspector", async () =>
        {
            if ( ToolDock is not null )
            {
                await ChangeToolDockAsync( "hide", "inspector" );
            }
            else
            {
                HideInspector();
            }
        } );
        _commandRouter.Register( "balance-source-columns", BalanceSourceColumns, SourceColumnsUnavailable );
        _commandRouter.Register( "focus-source-divider", FocusSourceDivider, SourceColumnsUnavailable );
        _commandRouter.Register( "refresh-outline", () =>
        {
            RefreshBookOutline();
            GlobalStatus.Text = UiText.BookOutlineRefreshedFromCurrentDrafts;
        } );
        _commandRouter.RegisterPrefix( ToolActionPrefix,
            async id =>
        {
            var parts = id.Split( ':', 3 );
            if ( parts.Length == 3 && ToolDock?.PaneIds.Contains( parts[ 2 ] ) == true )
            {
                await ChangeToolDockAsync( parts[ 1 ], parts[ 2 ] );
            }
        },
            () => ToolDock is null || _closingDocument.Suppressed ? UiText.WaitForTheCurrentToolOrDocumentOperation : null );
        RegisterPanelFocusCommands();
        RegisterPanelToggleCommands();
    }

    private bool HasActiveBookTab => State.Mode == WorkMode.Edit && !PdfFocused && State.ActivePath is not null;

    private string? SourceColumnsUnavailable() => ActiveSourceColumns is null ? UiText.ShowAtLeastTwoSourceColumnsFirst : null;
}
