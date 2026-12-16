using static Vipl.BookProof.Core.WorkspaceDockingState;
using Avalonia.Input;
using Avalonia.Threading;
using Vipl.BookProof.Review.Localization;
using Vipl.BookProof.Ribbon.Workspaces;
using Vipl.BookProof.Shell;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    internal DockWorkspace? ToolDock { get; private set; }
    internal Task FloatingToolCommandTask { get; private set; } = Task.CompletedTask;

    private string ToolTitle( string id ) => id switch
    {
        ChangesPane => ControlsText.Changes,
        BookPane => NavigationText.Contents,
        InspectorPane => UiText.Inspector,
        CorrectionPane => ReviewText.Correction,
        ValidationPane => ControlsText.Validation,
        FindPane => UiText.FindInEPUB,
        PdfAlignmentPane => UiText.PDFAlignment,
        _ => _runtime.Panels.Title( id ) ?? id
    };

    private void InitializeToolDocking()
    {
        var right = new TabControl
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
        ToolsDocking.Attach( ToolDock, right );
        foreach ( var region in new[] { _navigation.Tabs, right, _document.Tools } )
        {
            region.SelectionChanged += ( _, _ ) => UpdatePanelToggles();
        }
        ToolDock.LayoutChanging += BeginDockReadingScope;
        ToolDock.LayoutMutationCompleted += EndDockReadingScope;
        ToolDock.FloatingKeyDown += ( _, e ) => Events.Start( () => ExecuteFloatingShortcutAsync( e ) );
        ToolsDocking.UpdateDockRegions();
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
        InspectorHost.Content = Surface( ToolsDocking.Frame( DockRegion.Right, right ) );
        right.Items.Add( inspector );
        return [ .. navTabs.Select( tab => Pane( tab, DockRegion.Left ) ),
            ( InspectorPane, UiText.Inspector, inspector, DockRegion.Right ),
            .. bottomTabs.Select( tab => Pane( tab, DockRegion.Bottom ) ),
            .. _ribbonToolPanes ];

        ( string Id, string Title, TabItem Tab, DockRegion Region ) Pane( TabItem tab, DockRegion region )
        {
            var id = ( string ) tab.Tag!;
            return ( id, ToolTitle( id ), tab, region );
        }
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

    private void SelectToolPane( string id, bool activate = true ) => ToolsDocking.Select( id, activate );

    internal Task ChangeToolDockAsync( string action, string id ) => ToolsDocking.ChangeAsync( action, id );

    private void OpenToolDockOptions() => ToolsDocking.OpenOptions( Commands[ "tool-docking" ], GlobalStatus );

    /// <summary>The reading restore a dock drag holds open from its start until its regions settle.</summary>
    private IDisposable? _dockReading;

    private DispatcherTimer? _dockScreenTimer;
    private string? _dockScreenSignature;

    private void BeginDockReadingScope()
    {
        if ( _dockReading is not null || _rendering.Suppressed || ToolsDocking.Restoring || _restoringToolLayout.Suppressed || _closed )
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
            ToolsDocking.UpdateDockRegions();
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
        if ( ToolDock is not null && !ToolsDocking.Restoring && !_restoringToolLayout.Suppressed )
        {
            State.Docking = ToolDock.CaptureProjectState();
        }
    }

    private void RestoreToolDockState( WorkspaceDockingState? saved ) => ToolsDocking.Restore( saved );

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
        _panels.SetBottom( false, 0 );
        ApplyResponsiveWorkspace();
    }

    private WorkspaceToolLayout CaptureToolLayout()
    {
        var editor = ( Grid ) DocumentHost.Content!;
        var result = WorkspaceToolLayout.Normalize( new()
        {
            NavigatorWidth = _panels.NavigatorWidth,
            InspectorWidth = _panels.InspectorWidth,
            BottomHeight = editor.RowDefinitions[ DocumentToolRow ].Height.Value > 0 ? editor.RowDefinitions[ DocumentToolRow ].Height.Value : State.ToolLayout?.BottomHeight ?? WorkspaceToolLayout.DefaultBottomHeight,
            BottomVisible = BottomHost.IsVisible,
            NavigatorTab = ToolsDocking.Navigator,
            InspectorTab = SelectedTab( _inspector.Tabs, InspectorTab.Text ),
            ToolTab = ToolsDocking.Bottom
        } );
        if ( !_restoringToolLayout.Suppressed && _layoutBeforeMaximize is null )
        {
            State.ToolLayout = result;
        }

        return result;
    }

    private void ApplyToolLayout( WorkspaceToolLayout? saved )
    {
        var tools = WorkspaceToolLayout.Normalize( saved ?? new()
        {
            NavigatorTab = WorkspaceTabs.DefaultNavigator( State.Mode ),
            ToolTab = WorkspaceTabs.DefaultBottom( State.Mode )
        } );
        State.ToolLayout = tools;
        _panels.RestoreWidths( tools );
        SelectNavigatorTool( tools.NavigatorTab );
        SelectTab( _inspector.Tabs, tools.InspectorTab );
        SelectBottomTool( WorkspaceTabs.Available( tools.ToolTab, State.Mode ) );
        _panels.SetBottom( tools.BottomVisible, tools.BottomHeight );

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

    private void ShowBottomTools() => _panels.ShowBottom( State.ToolLayout );

    private bool CanUsePdfLayout => LayoutCommands.HasPdfLayout( Session.Project );

    private string? WorkspaceLayoutUnavailable( string command ) => LayoutCommands.Refusal( Session.Project, command, UiText.Lookup );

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
        if ( command == WorkspaceLayoutChoice.Edit )
        {
            RememberEditingArrangement( command );
        }

        CaptureWorkspaceReading();
        CancelSynchronization();
        ActiveSourceCompletion?.Close();
        var current = WorkspaceLayouts.Current( State );
        if ( command == LayoutCommands.Save )
        {
            LayoutCommands.Store( Session, current, CaptureLayoutPreset() );
            GlobalStatus.Text = UiText.Format( UiText.LayoutStoredInThisProjectSaveProjectToPersist, LayoutTitle( current ) );
            return;
        }
        var reset = command == LayoutCommands.Reset;
        var kind = reset
            ? WorkspaceLayoutChoice.ResetTarget( current, Session.Project.After is not null, CanUsePdfLayout )
            : WorkspaceLayoutChoice.Target( command, current );
        var ( preset, custom ) = LayoutCommands.Select( State, kind, reset );
        var session = Session;
        await ApplyLayoutPresetAsync( kind, preset );
        if ( _closed || !ReferenceEquals( Session, session ) )
            return;
        GlobalStatus.Text = reset ? UiText.Format( UiText.DefaultLayoutRestoredSavedSlotsRetained, LayoutTitle( kind ) ) : UiText.Format( UiText.LayoutLoadedDraftsAndReadingPositionsRetained, LayoutTitle( kind ), custom ? UiText.SavedLayoutSuffix : UiText.DefaultLayoutSuffix );
    }

    /// <summary>Arranges the workspace as a preset describes: panels, source views, tool sizes, docking and the ribbon.</summary>
    private async Task ApplyLayoutPresetAsync( WorkspaceLayoutKind kind, WorkspaceLayoutPreset preset )
    {
        var session = Session;
        using ( _restoringToolLayout.Enter() )
        {
            ApplyLayoutPanels( kind, preset );
            ApplyLayoutSources( preset );
            _focusRestoredDocument = true;
            await RefreshAfterDraftEditAsync();
            if ( _closed || !ReferenceEquals( Session, session ) )
                return;
            ApplyToolLayout( preset.Tools );
            ToolDock?.RestoreProjectSelections( preset.Docking );
            RestoreDockReading();
            SelectRibbonTab( preset.RibbonTab );
            SetRibbonCollapsed( preset.RibbonCollapsed );
        }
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

    private readonly WorkspacePanelLayout _panels;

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
        _panels.Arrange( width, State, ToolDock, EditorMaximized );
        UpdatePanelToggles();
    }

    private void RegisterWorkspaceActivation()
    {
        StudioWorkspaces.Register( _commandRouter, SwitchWorkspaceAsync, WorkspaceUnavailable );
    }

    private void RegisterWorkspaceCommands()
    {
        RegisterAppearanceCommands();
        RegisterLayoutCommands();
        RegisterCustomWorkspaces();
        RegisterReferenceSources();
        RegisterDocumentTabCommands();
        RegisterPanelCommands();
    }

    private void RegisterAppearanceCommands()
    {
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

    private void RegisterLayoutCommands()
    {
        LayoutCommands commands = new( () => _closed ? null : WorkspaceSession, UiText.Lookup );
        commands.Register( _commandRouter, ChangeWorkspaceLayoutAsync, ComparisonSourcesReadyAsync, SwitchWorkModeAsync );
    }

    private async Task<bool> ComparisonSourcesReadyAsync()
    {
        if ( WorkspaceSession is not { } view )
            return false;
        var ready = await view.ComparisonReadyAsync( () => ChooseBookSourceAsync( BookSide.Original ), Missing );
        return ready && !_closed;

        void Missing()
        {
            if ( !_closed )
            {
                GlobalStatus.Text = UiText.ComparisonNeedsAnOriginal;
            }
        }
    }

    private Task SwitchWorkModeAsync( WorkMode mode )
    {
        SetWorkMode( mode );
        return RefreshAfterStructureChangeAsync();
    }

    /// <summary>Ribbon collapse, automatic and docked panels, source dividers, the outline and the tool and focus command families.</summary>
    private void RegisterPanelCommands()
    {
        PanelLayoutCommands layout = new( () => _closed ? null : WorkspaceSession, () => ActiveSourceColumns is not null, UiText.Lookup );
        layout.Register( _commandRouter, new( SetRibbonCollapsed, ApplyResponsiveWorkspace, OpenToolDockOptions,
            HideInspectorAsync, BalanceSourceColumns, FocusSourceDivider, RefreshBookOutline, status => GlobalStatus.Text = status ) );
        DockCommands.Register( _commandRouter, _runtime.Panels, ChangeToolDockAsync,
            () => ToolDock is null || _closingDocument.Suppressed ? UiText.WaitForTheCurrentToolOrDocumentOperation : null );
        PanelFocusCommands.Register( _commandRouter, FocusToolAsync );
        RegisterPanelToggleCommands();
    }

    private Task HideInspectorAsync()
    {
        if ( ToolDock is not null )
            return ChangeToolDockAsync( "hide", InspectorPane );
        HideInspector();
        return Task.CompletedTask;
    }
}
