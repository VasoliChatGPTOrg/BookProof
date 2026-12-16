using Vipl.BookProof.Core;
using Vipl.BookProof.Shell.Panels;
using Vipl.BookProof.UI.Diagnostics;
using static Vipl.BookProof.Core.WorkspaceDockingState;
using static Vipl.BookProof.Shell.Panels.DocumentSurface;

namespace Vipl.BookProof.Shell.Docking;

public interface IDockToolHost
{
    WorkspaceState State { get; }
    bool FileWriteInProgress { get; }

    void Track( string id, Control control );

    Task ExecuteAsync( string id );

    string ToolTitle( string id );

    void Report( string message );

    void CaptureWorkspaceReading();

    Task OpenComparisonAsync();

    void ShowBottomTools();

    void RegionsChanged();
}

/// <summary>Maintains the selection, pinning, headers, menu and visible regions of a workspace's tools.</summary>
public sealed partial class DockTools<TWindow>( IDockToolHost host, INameScope names, EventWork events, TabControl navigation, DocumentSurface document )
    where TWindow : ContentControl, IFloatingTool
{
    private readonly SuppressionScope _restoringDockLayout = new();
    private DockLayout<TWindow>? ToolDock { get; set; }
    private WorkspaceState State => host.State;
    private TabControl? _rightDockTabs;
    private bool _dockBottomCollapsed;
    private NavigatorTool _lastNavigatorTool;
    private BottomTool _lastBottomTool;

    public bool Restoring => _restoringDockLayout.Suppressed;
    public NavigatorTool Navigator => ToolDock is null ? WorkspaceTabs.NavigatorFor( SelectedPane( navigation ) ) ?? _lastNavigatorTool : _lastNavigatorTool;
    public BottomTool Bottom => ToolDock is null ? WorkspaceTabs.BottomFor( SelectedPane( document.Tools ) ) ?? _lastBottomTool : _lastBottomTool;

    public void Attach( DockLayout<TWindow> dock, TabControl right )
    {
        ToolDock = dock;
        _rightDockTabs = right;
        _lastNavigatorTool = WorkspaceTabs.DefaultNavigator( State.Mode );
        _lastBottomTool = WorkspaceTabs.DefaultBottom( State.Mode );
        ToolDock.Show( WorkspaceTabs.PaneId( _lastNavigatorTool ), false );
        ToolDock.Show( InspectorPane, false );
        ToolDock.Show( WorkspaceTabs.PaneId( _lastBottomTool ), false );
        dock.LayoutChanged += UpdateDockRegions;
        dock.PinChanged += ( id, _ ) => RememberDockPins( id );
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

    public void Select( string id, bool activate = true )
    {
        if ( ToolDock is null )
        {
            SelectTab( WorkspaceTabs.NavigatorFor( id ) is null ? document.Tools : navigation, id );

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
                    host.ShowBottomTools();
                    break;
                default:
                    throw new System.Diagnostics.UnreachableException();
            }
        }
        UpdateDockRegions();
    }

    public void UpdateDockRegions()
    {
        if ( ToolDock is null || Restoring )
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
        navigation.Classes.Set( StudioClasses.InspectorOnlyDock, ToolDock.Count( DockRegion.Left ) == 1 );
        _rightDockTabs?.Classes.Set( StudioClasses.InspectorOnlyDock,
            ToolDock.Count( DockRegion.Right ) == 1 && ToolDock.RegionFor( InspectorPane ) == DockRegion.Right && !ToolDock.IsHidden( "inspector" ) && !ToolDock.IsFloating( "inspector" ) );
        var hasBottom = ToolDock.Count( DockRegion.Bottom ) > 0;
        switch ( hasBottom )
        {
            case false when document.Bottom.IsVisible:
                _dockBottomCollapsed = true;
                document.Bottom.IsVisible = false;
                document.Root.RowDefinitions[ DocumentToolRow ].Height = new( 0 );
                document.Root.RowDefinitions[ DocumentToolDividerRow ].Height = new( 0 );
                break;
            case true when _dockBottomCollapsed:
                _dockBottomCollapsed = false;
                host.ShowBottomTools();
                break;
        }
        foreach ( var id in ToolDock.PaneIds )
        {
            if ( ToolDock.FloatingWindow( id ) is { } window )
            {
                window.IsEnabled = !host.FileWriteInProgress;
            }
        }

        host.RegionsChanged();
    }

    public async Task ChangeAsync( string action, string id )
    {
        if ( ToolDock is null || host.FileWriteInProgress || !ToolDock.PaneIds.Contains( id ) )
            return;
        if ( DockAction.All.FirstOrDefault( entry => entry.Id == action ) is not { } operation )
            return;
        var caption = operation.Caption( ToolDock.IsPinned( id ) );
        if ( id == CorrectionPane && action != "hide" && State.Mode != WorkMode.Compare )
        {
            await host.OpenComparisonAsync();
        }
        host.CaptureWorkspaceReading();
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
                Select( id );
                break;
        }
        if ( id == InspectorPane && action == "hide" && ToolDock.RegionFor( id ) == DockRegion.Right && ToolDock.Count( DockRegion.Right ) == 0 )
        {
            State.InspectorHidden = true;
            State.InspectorPinned = false;
        }
        UpdateDockRegions();
        host.Report( ControlsText.Format( ShellText.Panel, host.ToolTitle( id ), caption ) );
    }

    public void OpenOptions( IEnumerable<Control> commands, Control fallback )
    {
        if ( ToolDock is null )
            return;
        var menu = new ContextMenu();
        var actions = DockAction.All;
        foreach ( var id in ToolDock.PaneIds )
        {
            var parent = new MenuItem
            {
                Header = host.ToolTitle( id )
            };
            foreach ( var action in actions )
            {
                var item = new MenuItem
                {
                    Header = action.Caption( ToolDock.IsPinned( id ) ),
                    Icon = Glyph( action.Icon ),
                    Tag = action.Command( id )
                };
                item.Click += ( _, _ ) => events.Start( () => host.ExecuteAsync( action.Command( id ) ) );
                parent.Items.Add( item );
            }
            menu.Items.Add( parent );
        }
        // The ribbon places Tool docking in a menu, so the command search can run it with no button to open at (#604).
        var anchor = ( Control? ) commands.OfType<Button>().FirstOrDefault( button => TopLevel.GetTopLevel( button ) is not null ) ?? fallback;

        anchor.ContextMenu = menu;
        menu.Open( anchor );
    }

    public void Restore( WorkspaceDockingState? saved )
    {
        if ( ToolDock is null )
            return;
        using ( _restoringDockLayout.Enter() )
        {
            ToolDock.RestoreProjectState( saved );
        }
        UpdateDockRegions();
    }
}
