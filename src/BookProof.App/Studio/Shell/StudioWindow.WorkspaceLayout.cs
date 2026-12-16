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
        BookPane => ControlsText.Contents,
        InspectorPane => UiText.Inspector,
        CorrectionPane => ReviewText.Correction,
        ValidationPane => ControlsText.Validation,
        FindPane => ShellText.FindInEPUB,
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
        var id = _commandRouter.Shortcut( e );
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

    private readonly SuppressionScope _restoringToolLayout = new();

    private WorkspaceArrangement<FloatingToolWindow>? _arrangement;

    private WorkspaceArrangement<FloatingToolWindow> Arrangement => _arrangement ??=
        new( PanelHost, ToolsDocking, _panels, _document, _inspector.Tabs, _restoringToolLayout );

    internal bool EditorMaximized => _arrangement?.EditorMaximized == true;

    private void ToggleEditorMaximized() => Arrangement.ToggleEditorMaximized();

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
            LayoutCommands.Store( Session, current, Arrangement.Capture() );
            GlobalStatus.Text = UiText.Format( UiText.LayoutStoredInThisProjectSaveProjectToPersist, LayoutTitle( current ) );
            return;
        }
        var reset = command == LayoutCommands.Reset;
        var kind = reset
            ? WorkspaceLayoutChoice.ResetTarget( current, Session.Project.After is not null, CanUsePdfLayout )
            : WorkspaceLayoutChoice.Target( command, current );
        var ( preset, custom ) = LayoutCommands.Select( State, kind, reset );
        var session = Session;
        await Arrangement.ApplyAsync( kind, preset );
        if ( _closed || !ReferenceEquals( Session, session ) )
            return;
        GlobalStatus.Text = reset ? UiText.Format( UiText.DefaultLayoutRestoredSavedSlotsRetained, LayoutTitle( kind ) ) : UiText.Format( UiText.LayoutLoadedDraftsAndReadingPositionsRetained, LayoutTitle( kind ), custom ? UiText.SavedLayoutSuffix : UiText.DefaultLayoutSuffix );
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
        foreach ( var action in QuickAccess.Secondary )
        {
            action.IsVisible = !phoneChrome;
        }

        // The book and save state stay in the document tab, the source header and the status bar.
        _ribbon.DocumentTitle.IsVisible = !phoneChrome;

        TabHeader.Fit();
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
            _ribbonChoices.Refresh();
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
        DockCommands.Register( _commandRouter, _runtime.Panels.Contains, ChangeToolDockAsync,
            () => ToolDock is null || _closingDocument.Suppressed ? UiText.WaitForTheCurrentToolOrDocumentOperation : null );
        PanelFocusCommands.Register( _commandRouter, FocusToolAsync );
        PanelToggles.Register( _commandRouter, TogglePanelAsync, PanelUnavailable );
    }

    private Task HideInspectorAsync()
    {
        if ( ToolDock is not null )
            return ChangeToolDockAsync( "hide", InspectorPane );
        HideInspector();
        return Task.CompletedTask;
    }
}
