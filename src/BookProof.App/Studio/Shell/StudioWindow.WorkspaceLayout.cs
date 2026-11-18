using static BookProof.Core.WorkspaceDockingState;
using Avalonia.Input;
using Avalonia.Threading;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    internal DockWorkspace? ToolDock { get; private set; }
    internal Task FloatingToolCommandTask { get; private set; } = Task.CompletedTask;

    private TabControl? _rightDockTabs;
    private bool _dockBottomCollapsed;
    private int _lastNavigatorTool, _lastBottomTool;
    private static readonly string[] NavigatorToolIds = ToolIds( ToolDockRegion.Left );
    private static readonly string[] BottomToolIds = ToolIds( ToolDockRegion.Bottom );

    private static string[] ToolIds( ToolDockRegion region ) => Defaults.Where( pane => pane.Region == region ).Select( pane => pane.Id ).ToArray();

    private static string ToolTitle( string id ) => id switch
    {
        ChangesPane => UiText.Changes,
        BookPane => UiText.Book,
        InspectorPane => UiText.Inspector,
        CorrectionPane => UiText.Correction,
        ValidationPane => UiText.Validation,
        FindPane => UiText.FindInEPUB,
        PdfAlignmentPane => UiText.PDFAlignment,
        _ => id
    };

    private void InitializeToolDocking()
    {
        var navigation = _navigatorControl;
        var bottom = _toolTabsControl;
        var navTabs = navigation.Items.OfType<TabItem>().ToArray();
        var bottomTabs = bottom.Items.OfType<TabItem>().ToArray();
        var inspectorContent = InspectorHost.Content;
        InspectorHost.Content = null;
        var inspector = new TabItem
        {
            Header = UiText.Inspector,
            Content = inspectorContent
        };
        var right = _rightDockTabs = new TabControl
        {
            Classes = { "studio-tool-tabs" }
        };
        InspectorHost.Content = Surface( right );
        right.Items.Add( inspector );
        var panes = new List<( string Id, string Title, TabItem Tab, DockRegion Region )>();
        for ( var index = 0; index < navTabs.Length; index ++ )
        {
            panes.Add( ( NavigatorToolIds[ index ], ToolTitle( NavigatorToolIds[ index ] ), navTabs[ index ], DockRegion.Left ) );
        }

        panes.Add( ( InspectorPane, UiText.Inspector, inspector, DockRegion.Right ) );
        for ( var index = 0; index < bottomTabs.Length; index ++ )
        {
            panes.Add( ( BottomToolIds[ index ], ToolTitle( BottomToolIds[ index ] ), bottomTabs[ index ], DockRegion.Bottom ) );
        }

        ToolDock = new DockWorkspace( this,
            Body,
            new Dictionary<DockRegion, TabControl>
        {
            {
                DockRegion.Left,
                navigation
            },
            {
                DockRegion.Right,
                right
            },
            {
                DockRegion.Bottom,
                bottom
            }
        },
            panes.ToArray() );
        ToolDock.CanModifyLayout = () => !_closed && !FileWriteInProgress && !_closingDocument;
        _lastNavigatorTool = State.Mode == WorkMode.Edit ? 1 : 0;
        _lastBottomTool = State.Mode == WorkMode.Edit ? 1 : 0;
        ToolDock.Show( NavigatorToolIds[ _lastNavigatorTool ], false );
        ToolDock.Show( InspectorPane, false );
        ToolDock.Show( BottomToolIds[ _lastBottomTool ], false );
        ToolDock.LayoutChanged += UpdateDockRegions;
        ToolDock.LayoutChanging += BeginDockReadingScope;
        ToolDock.LayoutMutationCompleted += EndDockReadingScope;
        ToolDock.PinChanged += ( id, _ ) =>
        {
            var region = ToolDock.RegionFor( id );
            var pinned = ToolDock.PaneIds.Any( pane => ToolDock.RegionFor( pane ) == region && ToolDock.IsPinned( pane ) );
            if ( region == DockRegion.Left )
            {
                State.NavigatorPinned = pinned;
            }

            if ( region == DockRegion.Right )
            {
                State.InspectorPinned = pinned;
                if ( pinned )
                {
                    State.InspectorHidden = false;
                }
            }
            UpdateDockRegions();
        };
        ToolDock.FloatingKeyDown += async ( _, e ) =>
        {
            if ( e.Handled || e.KeyModifiers.HasFlag( KeyModifiers.Alt ) || !( e.KeyModifiers.HasFlag( KeyModifiers.Control ) || e.KeyModifiers.HasFlag( KeyModifiers.Meta ) ) )
                return;
            var id = CommandRouter.Shortcut( e );
            if ( id is null )
                return;
            e.Handled = true;
            FloatingToolCommandTask = ExecuteAsync( id );
            await FloatingToolCommandTask;
        };
        UpdateDockRegions();
        StartDockScreenTracking();
    }

    private bool ToolPaneSelected( string id ) => ToolDock?.IsSelected( id ) ?? ( id == FindPane && _toolTabsControl.SelectedIndex == 2 );

    private void SelectNavigatorTool( int index ) => SelectToolPane( NavigatorToolIds[ Math.Clamp( index, 0, NavigatorToolIds.Length - 1 ) ], false );

    private void SelectBottomTool( int index ) => SelectToolPane( BottomToolIds[ Math.Clamp( index, 0, BottomToolIds.Length - 1 ) ], false );

    private void SelectToolPane( string id, bool activate = true )
    {
        if ( ToolDock is null )
        {
            var nav = Array.IndexOf( NavigatorToolIds, id );
            if ( nav >= 0 )
            {
                _navigatorControl.SelectedIndex = nav;
            }

            var bottom = Array.IndexOf( BottomToolIds, id );
            if ( bottom >= 0 )
            {
                _toolTabsControl.SelectedIndex = bottom;
            }

            return;
        }
        using var mutation = ToolDock.BeginLayoutChange();
        ToolDock.Show( id, activate );
        var region = ToolDock.RegionFor( id );
        if ( activate && !ToolDock.IsFloating( id ) )
        {
            if ( region == DockRegion.Left )
            {
                State.NavigatorPinned = true;
            }
            else if ( region == DockRegion.Right )
            {
                State.InspectorHidden = false;
                State.InspectorPinned = true;
            }
            else if ( region == DockRegion.Bottom )
            {
                ShowBottomTools();
            }
        }
        UpdateDockRegions();
    }

    private void UpdateDockRegions()
    {
        if ( ToolDock is null || _restoringDockLayout )
            return;
        var selected = ToolDock.LastSelectedId;
        var nav = Array.IndexOf( NavigatorToolIds, selected );
        var tool = Array.IndexOf( BottomToolIds, selected );
        if ( nav >= 0 )
        {
            _lastNavigatorTool = nav;
        }

        if ( tool >= 0 )
        {
            _lastBottomTool = tool;
        }

        _rightDockTabs?.Classes.Set( "studio-inspector-only-dock", ToolDock.Count( DockRegion.Right ) == 1 && ToolDock.RegionFor( InspectorPane ) == DockRegion.Right && !ToolDock.IsHidden( "inspector" ) && !ToolDock.IsFloating( "inspector" ) );
        var document = ( Grid ) DocumentHost.Content!;
        var hasBottom = ToolDock.Count( DockRegion.Bottom ) > 0;
        if ( !hasBottom && BottomHost.IsVisible )
        {
            _dockBottomCollapsed = true;
            BottomHost.IsVisible = false;
            document.RowDefinitions[ 4 ].Height = new( 0 );
            document.RowDefinitions[ 3 ].Height = new( 0 );
        }
        else if ( hasBottom && _dockBottomCollapsed )
        {
            _dockBottomCollapsed = false;
            ShowBottomTools();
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
        if ( !_rendering && !_closed && ToolPaneSelected( FindPane ) )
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
            await RefreshLiveAsync();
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
    private const string FocusPanelPrefix = "focus-";

    private static ( string Id, string Label )[] ToolActions() => [
        ( "show", UiText.Show ),
        ( "left", UiText.DockLeft ),
        ( "right", UiText.DockRight ),
        ( "bottom", UiText.DockBottom ),
        ( "float", UiText.Float ),
        ( "pin", UiText.Pin ),
        ( "hide", UiText.Hide )
    ];

    private IEnumerable<CommandDefinition> ToolDockCommandDefinitions() =>
        from id in ToolDock?.PaneIds ?? []
        from action in ToolActions()
        select new CommandDefinition( $"{ToolActionPrefix}{action.Id}:{id}",
            UiText.Format( UiText.ToolPanelAction, action.Label, ToolTitle( id ).ToLower( System.Globalization.CultureInfo.CurrentUICulture ) ),
            UiText.Panels );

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
            foreach ( var ( action, label ) in ToolActions() )
            {
                var item = new MenuItem
                {
                    Header = action == "pin" && ToolDock.IsPinned( id ) ? UiText.Unpin : label
                };
                item.Click += async ( _, _ ) => await ChangeToolDockAsync( action, id );
                parent.Items.Add( item );
            }
            menu.Items.Add( parent );
        }
        Control anchor = Commands[ "tool-docking" ].OfType<Button>().First();
        if ( TopLevel.GetTopLevel( anchor ) is null )
        {
            anchor = GlobalStatus;
        }

        anchor.ContextMenu = menu;
        menu.Open( anchor );
    }

    private bool _restoringDockLayout, _dockReadingScope, _dockPreviousRestoringLocations;
    private DispatcherTimer? _dockScreenTimer;
    private string? _dockScreenSignature;

    private void BeginDockReadingScope()
    {
        if ( _dockReadingScope || _rendering || _restoringDockLayout || _restoringToolLayout || _closed )
            return;
        CaptureWorkspaceReading();
        _dockPreviousRestoringLocations = _restoringLocations;
        _restoringLocations = true;
        _dockReadingScope = true;
    }

    private void EndDockReadingScope()
    {
        if ( !_dockReadingScope )
            return;
        try
        {
            UpdateDockRegions();
            RestoreWorkspaceReading();
        }
        finally
        {
            _restoringLocations = _dockPreviousRestoringLocations;
            _dockReadingScope = false;
        }
    }

    private void CaptureToolDockState()
    {
        if ( ToolDock is not null && !_restoringDockLayout && !_restoringToolLayout )
        {
            State.Docking = ToolDock.CaptureProjectState();
        }
    }

    private void RestoreToolDockState( WorkspaceDockingState? saved )
    {
        if ( ToolDock is null )
            return;
        _restoringDockLayout = true;
        try
        {
            ToolDock.RestoreProjectState( saved );
        }
        finally
        {
            _restoringDockLayout = false;
        }
        UpdateDockRegions();
    }

    private void RestoreDockReading()
    {
        var previous = _restoringLocations;
        _restoringLocations = true;
        try
        {
            RestoreWorkspaceReading();
        }
        finally
        {
            _restoringLocations = previous;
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
            var signature = string.Join( "|", Screens.All.Select( screen => screen.WorkingArea.ToString() + ":" + screen.Scaling ) );
            if ( signature == _dockScreenSignature )
                return;
            _dockScreenSignature = signature;
            ToolDock.EnsureFloatingReachable();
            CaptureToolDockState();
        };
        _dockScreenTimer.Start();
        Closed += ( _, _ ) => _dockScreenTimer.Stop();
    }

    private bool _restoringToolLayout;

    private WorkspaceToolLayout CaptureToolLayout()
    {
        var editor = ( Grid ) DocumentHost.Content!;
        double Width( int column, GridLength remembered, double fallback ) => Body.ColumnDefinitions[ column ].Width.Value > 0 ? Body.ColumnDefinitions[ column ].Width.Value : remembered.IsAbsolute ? remembered.Value : fallback;
        var result = WorkspaceToolLayout.Normalize( new()
        {
            NavigatorWidth = Width( 0, _navigatorPanelWidth, 260 ),
            InspectorWidth = Width( 4, _inspectorPanelWidth, 250 ),
            BottomHeight = editor.RowDefinitions[ 4 ].Height.Value > 0 ? editor.RowDefinitions[ 4 ].Height.Value : State.ToolLayout?.BottomHeight ?? WorkspaceToolLayout.DefaultBottomHeight,
            BottomVisible = BottomHost.IsVisible,
            NavigatorTab = ToolDock is null ? _navigatorControl.SelectedIndex : _lastNavigatorTool,
            InspectorTab = _inspectorTabsControl.SelectedIndex,
            ToolTab = ToolDock is null ? _toolTabsControl.SelectedIndex : _lastBottomTool
        } );
        if ( !_restoringToolLayout )
        {
            State.ToolLayout = result;
        }

        return result;
    }

    private void ApplyToolLayout( WorkspaceToolLayout? saved )
    {
        var tools = WorkspaceToolLayout.Normalize( saved ?? new()
        {
            NavigatorTab = State.Mode == WorkMode.Edit ? 1 : 0,
            ToolTab = State.Mode == WorkMode.Edit ? 1 : 0
        } );
        State.ToolLayout = tools;
        _navigatorPanelWidth = new( tools.NavigatorWidth );
        _inspectorPanelWidth = new( tools.InspectorWidth );
        Body.ColumnDefinitions[ 0 ].Width = _navigatorPanelWidth;
        Body.ColumnDefinitions[ 4 ].Width = _inspectorPanelWidth;
        SelectNavigatorTool( tools.NavigatorTab );
        _inspectorTabsControl.SelectedIndex = tools.InspectorTab;
        SelectBottomTool( State.Mode == WorkMode.Edit && tools.ToolTab == 0 ? 1 : tools.ToolTab );
        var editor = ( Grid ) DocumentHost.Content!;
        BottomHost.IsVisible = tools.BottomVisible;
        editor.RowDefinitions[ 4 ].Height = new( tools.BottomVisible ? tools.BottomHeight : 0 );
        editor.RowDefinitions[ 3 ].Height = new( tools.BottomVisible ? 5 : 0 );
        foreach ( var splitter in editor.Children.OfType<GridSplitter>().Where( splitter => Grid.GetRow( splitter ) == 3 ) )
        {
            splitter.IsVisible = tools.BottomVisible;
        }

        ApplyResponsiveWorkspace();
        UpdateLayout();
    }

    private void EnsureBottomToolSpace( string pane, string minimumHeight )
    {
        if ( ToolDock is not null && ( ToolDock.IsFloating( pane ) || ToolDock.RegionFor( pane ) != DockRegion.Bottom ) )
            return;

        var height = StudioLayout.Number( minimumHeight, this );
        if ( DocumentHost.Content is Grid document && document.RowDefinitions[ 4 ].Height.Value < height )
        {
            document.RowDefinitions[ 4 ].Height = new( height );
        }
    }

    private void ShowBottomTools()
    {
        var editor = ( Grid ) DocumentHost.Content!;
        BottomHost.IsVisible = true;
        if ( editor.RowDefinitions[ 4 ].Height.Value < WorkspaceToolLayout.MinimumBottomHeight )
        {
            editor.RowDefinitions[ 4 ].Height = new( State.ToolLayout?.BottomHeight ?? WorkspaceToolLayout.DefaultBottomHeight );
        }

        editor.RowDefinitions[ 3 ].Height = new( 5 );
        foreach ( var splitter in editor.Children.OfType<GridSplitter>().Where( splitter => Grid.GetRow( splitter ) == 3 ) )
        {
            splitter.IsVisible = true;
        }
    }

    private string? WorkspaceLayoutUnavailable( string command )
    {
        if ( command == "layout-edit" )
            return Session.Project.After is null ? UiText.OpenARevisionEPUBForTheEditLayout : null;
        if ( command == "layout-pdf" )
            return Session.Project.Before is null || Session.Project.After is null || Session.Project.PdfContent.IsDefault ? UiText.OpenOriginalRevisionAndPDFSourcesForThePDF : null;
        if ( command is "layout-compare" or "layout-save" )
            return Session.Project.Before is null && Session.Project.After is null ? UiText.OpenABookSourceBeforeUsingOrSavingA : null;
        return null;
    }

    private WorkspaceLayoutPreset CaptureLayoutPreset()
    {
        var preset = new WorkspaceLayoutPreset
        {
            Docking = ToolDock?.CaptureProjectState(),
            NavigatorPinned = State.NavigatorPinned,
            InspectorPinned = State.InspectorPinned,
            InspectorHidden = State.InspectorHidden,
            RibbonCollapsed = State.RibbonCollapsed,
            RibbonTab = Ribbon.SelectedIndex,
            TwoWayWeights = State.SourcePaneWeights( 2 ).ToList(),
            ThreeWayWeights = State.SourcePaneWeights( 3 ).ToList(),
            Tools = CaptureToolLayout()
        };
        foreach ( var side in Enum.GetValues<BookSide>() )
        {
            if ( Session.BookFor( side ) is { } book && State.ResourceFor( side, book ) is { } path )
            {
                var view = State.ViewFor( side, path );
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
        if ( WorkspaceLayoutUnavailable( command ) is { } reason )
        {
            GlobalStatus.Text = reason;
            return;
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
        var kind = command switch
        {
            "layout-edit" => WorkspaceLayoutKind.Edit,
            "layout-pdf" => WorkspaceLayoutKind.PdfCompare,
            "layout-compare" => WorkspaceLayoutKind.Compare,
            _ => current
        };
        if ( command == "layout-reset" && ( kind == WorkspaceLayoutKind.Edit && Session.Project.After is null || kind == WorkspaceLayoutKind.PdfCompare && WorkspaceLayoutUnavailable( "layout-pdf" ) is not null ) )
        {
            kind = WorkspaceLayoutKind.Compare;
        }

        var custom = command != "layout-reset" && State.LayoutPresets.TryGetValue( kind, out _ );
        var preset = custom ? WorkspaceLayouts.Normalize( State.LayoutPresets[ kind ], kind ) : WorkspaceLayouts.Default( kind );
        _restoringToolLayout = true;
        try
        {
            _pdfFocused = false;
            State.ThreeWay = kind == WorkspaceLayoutKind.PdfCompare;
            SetWorkMode( kind == WorkspaceLayoutKind.Edit ? WorkMode.Edit : WorkMode.Compare );
            State.NavigatorPinned = preset.NavigatorPinned;
            State.InspectorPinned = preset.InspectorPinned;
            State.InspectorHidden = preset.InspectorHidden;
            State.TwoWayPaneWeights = [ .. preset.TwoWayWeights ];
            State.ThreeWayPaneWeights = [ .. preset.ThreeWayWeights ];
            RestoreToolDockState( preset.Docking );
            foreach ( var ( side, source ) in preset.Sources )
            {
                if ( Session.BookFor( side ) is { } book && State.ResourceFor( side, book ) is { } path )
                {
                    var view = State.ViewFor( side, path );
                    view.Editor = book.FindDocument( path ) is not null ? source.Editor : EditorView.Code;
                    view.SplitRatio = source.SplitRatio;
                    State.StackedSplits[ side ] = source.Stacked;
                }
            }

            if ( State.ActivePath is { } active )
            {
                State.Editor = State.ViewFor( State.ActiveSide, active ).Editor ?? EditorView.Design;
            }

            _focusRestoredDocument = true;
            await RefreshLiveAsync( false );
            ApplyToolLayout( preset.Tools );
            ToolDock?.RestoreProjectSelections( preset.Docking );
            RestoreDockReading();
            Ribbon.SelectedIndex = preset.RibbonTab;
            SetRibbonCollapsed( preset.RibbonCollapsed );
        }
        finally
        {
            _restoringToolLayout = false;
        }
        GlobalStatus.Text = command == "layout-reset" ? UiText.Format( UiText.DefaultLayoutRestoredSavedSlotsRetained, LayoutTitle( kind ) ) : UiText.Format( UiText.LayoutLoadedDraftsAndReadingPositionsRetained, LayoutTitle( kind ), ( custom ? " saved" : " default" ) );
    }

    private static string LayoutTitle( WorkspaceLayoutKind kind ) => kind switch
    {
        WorkspaceLayoutKind.Edit => "Edit",
        WorkspaceLayoutKind.PdfCompare => "PDF 3-way",
        _ => "Compare"
    };

    private GridLength _navigatorPanelWidth, _inspectorPanelWidth;

    private void ApplyResponsiveWorkspace()
    {
        var width = ClientSize.Width > 0 ? ClientSize.Width : Width;
        var triple = State.Mode == WorkMode.Compare && State.ThreeWay;
        var hideNavigator = ToolDock?.Count( DockRegion.Left ) == 0 || width < StudioLayout.Number( "Shell.NavigatorHideBelow" ) && !State.NavigatorPinned;
        var hideInspector = ToolDock?.Count( DockRegion.Right ) == 0 || State.InspectorHidden || ( width < StudioLayout.Number( "Shell.InspectorHideBelow" ) || triple ) && !State.InspectorPinned;
        ConstrainPanelWidths( width, hideNavigator, hideInspector );
        ApplyPanel( LeftHost, 0, 1, hideNavigator, ref _navigatorPanelWidth );
        ApplyPanel( InspectorHost, 4, 3, hideInspector, ref _inspectorPanelWidth );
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
        double Fit( double value, double min ) => min + ( requested > 0 ? extra * Math.Max( 0, value - min ) / requested : 0 );
        if ( left > 0 )
        {
            _navigatorPanelWidth = new( Fit( left, leftMinimum ) );
            Body.ColumnDefinitions[ 0 ].Width = _navigatorPanelWidth;
        }
        if ( right > 0 )
        {
            _inspectorPanelWidth = new( Fit( right, rightMinimum ) );
            Body.ColumnDefinitions[ 4 ].Width = _inspectorPanelWidth;
        }
    }

    private void ApplyPanel( Control panel, int column, int gutter, bool hide, ref GridLength remembered )
    {
        var definition = Body.ColumnDefinitions[ column ];
        if ( hide && definition.Width.Value > 0 )
        {
            remembered = definition.Width;
            definition.Width = new( 0 );
        }
        else if ( !hide && definition.Width.Value == 0 )
        {
            definition.Width = remembered;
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
        _commandRouter.Register( [ "layout-edit", "layout-compare", "layout-pdf", "layout-save", "layout-reset" ], ChangeWorkspaceLayoutAsync, WorkspaceLayoutUnavailable );
        _commandRouter.Register( [ "theme-light", "theme-dark", "theme-system" ],
            id =>
        {
            var theme = id == "theme-light" ? AppearancePreference.Light : id == "theme-dark" ? AppearancePreference.Dark : AppearancePreference.System;
            StudioAppearance.Apply( theme );
            UpdateAppearanceStatus();
            GlobalStatus.Text = UiText.Format( UiText.AppearanceLocalProcessing, theme );
            return;
        } );
        _commandRouter.Register( "paper-theme", async () =>
        {
            State.DarkPaper = !State.DarkPaper;
            await RefreshLiveAsync();
            GlobalStatus.Text = State.DarkPaper ? UiText.DarkDocumentPaper : UiText.LightDocumentPaper;
        } );
        _commandRouter.Register( "three-way", async () =>
        {
            State.ThreeWay = true;
            SetWorkMode( WorkMode.Compare );
            await RefreshLiveAsync();
        } );
        _commandRouter.Register( "two-way", async () =>
        {
            State.ThreeWay = false;
            await RefreshLiveAsync();
        } );
        _commandRouter.Register( "mode-edit", async () =>
        {
            SetWorkMode( WorkMode.Edit );
            await RefreshLiveAsync();
        }, RevisionUnavailable );
        _commandRouter.Register( "mode-compare", async () =>
        {
            SetWorkMode( WorkMode.Compare );
            await RefreshLiveAsync();
        } );
        _commandRouter.Register( [ "move-tab-left", "move-tab-right" ],
            async id =>
        {
            if ( !_pdfFocused && State.ActivePath is { } moving )
            {
                await MoveDocumentTabAsync( new( State.ActiveSide, moving ), id == "move-tab-left" ? - 1 : 1 );
            }
        },
            _ => HasActiveBookTab ? null : UiText.SelectAnOpenBookDocumentToReorder );
        _commandRouter.Register( "close-document",
            async () =>
        {
            if ( !_pdfFocused && State.ActivePath is { } closing )
            {
                await CloseDocumentTabAsync( new( State.ActiveSide, closing ) );
            }
        },
            () => HasActiveBookTab ? null : UiText.SelectAnOpenBookDocumentToClose );
        _commandRouter.Register( "collapse-ribbon", () => SetRibbonCollapsed( !State.RibbonCollapsed ) );
        _commandRouter.Register( "auto-panels", () => RestoreAutomaticPanels() );
        _commandRouter.Register( "tool-docking", () => OpenToolDockOptions() );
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
            () => ToolDock is null || _closingDocument ? UiText.WaitForTheCurrentToolOrDocumentOperation : null );
        _commandRouter.RegisterPrefix( FocusPanelPrefix, id => FocusToolAsync( id[ FocusPanelPrefix.Length .. ] ) );
    }

    private bool HasActiveBookTab => !_pdfFocused && State.ActivePath is not null;

    private string? RevisionUnavailable() => Session.Project.After is null ? UiText.OpenARevisionEPUBFirst : null;

    private string? SourceColumnsUnavailable() => ActiveSourceColumns is null ? UiText.ShowAtLeastTwoSourceColumnsFirst : null;
}
