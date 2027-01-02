using Vipl.BookProof.Shell;
using static Vipl.BookProof.WorkspaceModel.WorkspaceDockingState;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    internal DockWorkspace? ToolDock { get; private set; }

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
        // Holds one reading open from the start of a dock drag until its regions settle.
        var reading = _owned.Add( new DockReading( _restoringLocations,
            () => !_rendering.Suppressed && !ToolsDocking.Restoring && !_restoringToolLayout.Suppressed && !_closed,
            CaptureWorkspaceReading, ToolsDocking.UpdateDockRegions, Positions.RestoreWorkspaceReading ) );
        ToolsDocking.Initialize( InspectorHost,
            _ribbonToolPanes,
            ( regions, panes ) =>
        {
            ToolDock = new DockWorkspace( this, Body, regions, panes )
            {
                CanModifyLayout = () => !_closed && !FileWriteInProgress && !_closingDocument.Suppressed
            };
            return ToolDock;
        },
            UpdatePanelToggles );
        ToolDock!.LayoutChanging += reading.Begin;
        ToolDock.LayoutMutationCompleted += reading.End;
        ToolDock.FloatingKeyDown += ( _, e ) => Shortcuts.RunFromTool( e );
        ToolsDocking.UpdateDockRegions();
        ToolDock.WatchMonitors( TimeSpan.FromMilliseconds( Options.Timing.DockScreenPollMilliseconds ), CaptureToolDockState );
    }

    private bool ToolPaneSelected( string id ) => ToolDock?.IsSelected( id ) ?? ( id == FindPane && SelectedPane( _document.Tools ) == FindPane );

    private void SelectNavigatorTool( NavigatorTool tool ) => SelectToolPane( WorkspaceTabs.PaneId( tool ), false );

    private void SelectBottomTool( BottomTool tool ) => SelectToolPane( WorkspaceTabs.PaneId( tool ), false );

    private void SelectToolPane( string id, bool activate = true ) => ToolsDocking.Select( id, activate );

    internal Task ChangeToolDockAsync( string action, string id ) => ToolsDocking.ChangeAsync( action, id );

    private void OpenToolDockOptions() => ToolsDocking.OpenOptions( Commands[ "tool-docking" ], GlobalStatus );

    private void CaptureToolDockState()
    {
        FloatingDocument.Capture();
        if ( ToolDock is not null && !ToolsDocking.Restoring && !_restoringToolLayout.Suppressed )
        {
            State.Docking = ToolDock.CaptureProjectState();
        }
    }

    private void RestoreDockReading()
    {
        using ( _restoringLocations.Enter() )
        {
            Positions.RestoreWorkspaceReading();
        }
    }

    private readonly SuppressionScope _restoringToolLayout = new();

    private WorkspaceArrangement<FloatingToolWindow> Arrangement => field ??= new( PanelHost, ToolsDocking, _panels, _document, _inspector.Tabs, _restoringToolLayout );

    internal bool EditorMaximized => Arrangement.EditorMaximized;

    private void ToggleEditorMaximized() => Arrangement.ToggleEditorMaximized();

    private bool DockedBelowText( string pane ) => ToolDock is not { } dock || !dock.IsFloating( pane ) && dock.RegionFor( pane ) == DockRegion.Bottom;

    /// <summary>Limit automatic growth to half the measured document area. Keep a taller row chosen by the reader.</summary>
    private void EnsureBottomToolSpace( string pane, string minimumHeight )
    {
        var height = StudioLayout.Number( minimumHeight, this );
        if ( DocumentHost.Bounds.Height > 0 )
        {
            height = Math.Min( height, DocumentHost.Bounds.Height / 2 );
        }

        if ( DockedBelowText( pane ) && DocumentHost.Content is Grid document && document.RowDefinitions[ DocumentToolRow ].Height.Value < height )
        {
            document.RowDefinitions[ DocumentToolRow ].Height = new( height );
        }
    }

    private void EnsureModulePaneSpace( string pane )
    {
        if ( _runtime.Panels.MinimumHeight( pane ) is { } height )
        {
            EnsureBottomToolSpace( pane, height );
        }
    }

    /// <summary>
    /// Offers the panes that the workspace opens with. The region below the text is closed in most default layouts, so it opens for a pane that
    /// belongs there, with the height that the pane needs.
    /// </summary>
    private void OpenWorkspacePanes()
    {
        if ( State.Mode == WorkMode.Edit )
        {
            State.EditingArrangement = ActiveWorkspace.Arrangement;
        }
        foreach ( var pane in ToolsDocking.Offer( ActiveWorkspace.Panes ).Where( DockedBelowText ) )
        {
            ShowTools( DockRegion.Bottom );
            EnsureModulePaneSpace( pane );
        }
    }

    private void ShowTools( DockRegion region ) => _panels.Show( region, State.ToolLayout );

    private string? WorkspaceLayoutUnavailable( string command ) => LayoutCommands.Refusal( Session.Project, command, UiText.Lookup );

    private LayoutController Layouts => field ??= new( () => _closed ? null : Session,
        PrepareLayoutChange,
        () => Arrangement.Capture(),
        ( kind, preset ) => Arrangement.ApplyAsync( kind, preset ),
        OpenWorkspacePanes,
        LayoutTitle,
        UiText.Lookup );

    private void PrepareLayoutChange()
    {
        CaptureWorkspaceReading();
        CancelSynchronization();
        ActiveSourceCompletion?.Close();
    }

    private Task ChangeWorkspaceLayoutAsync( string command ) => ShowLayoutResultAsync( Layouts.ChangeAsync( command ) );

    private static string LayoutTitle( WorkspaceLayoutKind kind ) => kind switch
    {
        WorkspaceLayoutKind.Edit => ShellText.Edit,
        WorkspaceLayoutKind.PdfCompare => UiText.PdfThreeWayLayout,
        _ => ShellText.Compare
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
        _status.Arrange( width );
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
        AssistantCommands.Register( _commandRouter, RunAssistantAsync, AssistantUnavailable );
        RegisterReferenceSources();
        RegisterDocumentTabCommands();
        RegisterPanelCommands();
    }

    private void RegisterAppearanceCommands()
    {
        AppearanceCommands.Register( _commandRouter,
            theme =>
        {
            Appearance.Choose( theme );
            _ribbonChoices.Refresh();
            Announcer.Announce( AnnouncementTopic.Appearance, UiText.Format( UiText.AppearanceLocalProcessing, UiText.Caption( theme ) ) );
        },
            ChooseInterfaceLanguage,
            SelectInterfaceLanguageAsync,
            async () =>
        {
            State.DarkPaper = !State.DarkPaper;
            await RefreshAfterStructureChangeAsync();
            GlobalStatus.Text = State.DarkPaper ? RibbonText.DarkDocumentPaper : UiText.LightDocumentPaper;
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
            HideInspectorAsync, BalanceSourceColumns, FocusSourceDivider, RefreshBookOutline, ToggleEditorMaximized, status => GlobalStatus.Text = status ) );
        var installed = _runtime.Panels.Panes.Select( panel => panel.Id ).ToArray();
        DockCommands.Register( _commandRouter, installed, ChangeToolDockAsync,
            () => ToolDock is null || _closingDocument.Suppressed ? UiText.WaitForTheCurrentToolOrDocumentOperation : null );
        PanelFocusCommands.Register( _commandRouter, FocusToolAsync );
        PanelToggles.Register( _commandRouter, TogglePanelAsync, PanelUnavailable, installed );
    }

    private Task HideInspectorAsync()
    {
        if ( ToolDock is not null )
            return ChangeToolDockAsync( "hide", InspectorPane );
        HideInspector();
        return Task.CompletedTask;
    }
}
