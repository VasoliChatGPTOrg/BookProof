using System.Collections.Immutable;
using System.Diagnostics;
using Vipl.BookProof.Core;
using Vipl.BookProof.Shell.Panels;
using Vipl.BookProof.UI.Diagnostics;
using static Vipl.BookProof.WorkspaceModel.WorkspaceDockingState;
using static Vipl.BookProof.Shell.Panels.DocumentSurface;

namespace Vipl.BookProof.Shell.Docking;

public interface IDockToolHost
{
    WorkspaceState State { get; }
    bool Writing { get; }

    void Track( string id, Control control );

    Task ExecuteAsync( string id );

    string ToolTitle( string id );

    void Report( string message );

    void CaptureReading();

    Task OpenComparisonAsync();

    /// <summary>Makes room for a tool that the reader asks for in a region.</summary>
    void ShowTools( DockRegion region );

    void RegionsChanged();
}

/// <summary>Maintains the selection, pinning, headers, menu and visible regions of a workspace's tools.</summary>
public sealed partial class DockTools<TWindow>( IDockToolHost host, INameScope names, EventWork events, TabControl navigation, DocumentSurface document )
    where TWindow : ContentControl, IFloatingTool
{
    private readonly SuppressionScope _restoringDockLayout = new();

    internal DockLayout<TWindow>? Layout { get; private set; }

    private WorkspaceState State => host.State;

    private TabControl? _rightDockTabs;
    private bool _dockBottomCollapsed;
    private NavigatorTool _lastNavigatorTool;
    private BottomTool _lastBottomTool;

    public bool Restoring => _restoringDockLayout.Suppressed;

    public NavigatorTool Navigator => Layout is null ? WorkspaceTabs.NavigatorFor( SelectedPane( navigation ) ) ?? _lastNavigatorTool : _lastNavigatorTool;

    public BottomTool Bottom => Layout is null ? WorkspaceTabs.BottomFor( SelectedPane( document.Tools ) ) ?? _lastBottomTool : _lastBottomTool;

    private void Attach( DockLayout<TWindow> dock, TabControl right )
    {
        Layout = dock;
        _rightDockTabs = right;
        _lastNavigatorTool = WorkspaceTabs.DefaultNavigator( State.Mode );
        _lastBottomTool = WorkspaceTabs.DefaultBottom( State.Mode );
        Layout.Show( WorkspaceTabs.PaneId( _lastNavigatorTool ), false );
        Layout.Show( InspectorPane, false );
        Layout.Show( WorkspaceTabs.PaneId( _lastBottomTool ), false );
        dock.LayoutChanged += UpdateDockRegions;
        dock.PinChanged += ( id, _ ) => RememberDockPins( id );
    }

    /// <summary>A region counts as pinned while any of its panes is pinned; pinning the Inspector also shows it.</summary>
    private void RememberDockPins( string id )
    {
        var region = Layout!.RegionFor( id );
        var pinned = Layout.PaneIds.Any( pane => Layout.RegionFor( pane ) == region && Layout.IsPinned( pane ) );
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

    /// <summary>
    /// Shows the installed ones of these panes, the last one in front, and returns them. It opens no region: a window that has no room for tools
    /// beside the document, such as a phone, shows them once the reader asks for the region.
    /// </summary>
    public ImmutableArray<string> Offer( IEnumerable<string> panes )
    {
        ImmutableArray<string> installed = [ .. panes.Where( id => Layout?.PaneIds.Contains( id ) == true ) ];
        foreach ( var id in installed )
        {
            Select( id, false );
        }

        return installed;
    }

    public void Select( string id, bool activate = true )
    {
        if ( Layout is null )
        {
            SelectTab( WorkspaceTabs.NavigatorFor( id ) is null ? document.Tools : navigation, id );

            return;
        }
        using var mutation = Layout.BeginLayoutChange();
        Layout.Show( id, activate );
        var region = Layout.RegionFor( id );
        if ( activate && !Layout.IsFloating( id ) )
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
                    break;
                default:
                    throw new UnreachableException();
            }

            host.ShowTools( region );
        }
        UpdateDockRegions();
    }

    public void UpdateDockRegions()
    {
        if ( Layout is null || Restoring )
            return;
        UpdateDockHeaders();
        var selected = Layout.LastSelectedId;
        if ( WorkspaceTabs.NavigatorFor( selected ) is { } navigator )
        {
            _lastNavigatorTool = navigator;
        }

        if ( WorkspaceTabs.BottomFor( selected ) is { } bottom )
        {
            _lastBottomTool = bottom;
        }

        // A region with one panel is named by its header alone.
        navigation.Classes.Set( StudioClasses.InspectorOnlyDock, Layout.Count( DockRegion.Left ) == 1 );
        _rightDockTabs?.Classes.Set( StudioClasses.InspectorOnlyDock,
            Layout.Count( DockRegion.Right ) == 1 && Layout.RegionFor( InspectorPane ) == DockRegion.Right && !Layout.IsHidden( "inspector" ) && !Layout.IsFloating( "inspector" ) );
        var hasBottom = Layout.Count( DockRegion.Bottom ) > 0;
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
                host.ShowTools( DockRegion.Bottom );
                break;
        }
        foreach ( var id in Layout.PaneIds )
        {
            if ( Layout.FloatingWindow( id ) is { } window )
            {
                window.IsEnabled = !host.Writing;
            }
        }

        host.RegionsChanged();
    }

    public async Task ChangeAsync( string action, string id )
    {
        if ( Layout is null || host.Writing || !Layout.PaneIds.Contains( id ) )
            return;
        if ( DockAction.All.FirstOrDefault( entry => entry.Id == action ) is not { } operation )
            return;
        var caption = operation.Caption( Layout.IsPinned( id ) );
        if ( id == CorrectionPane && action != "hide" && State.Mode != WorkMode.Compare )
        {
            await host.OpenComparisonAsync();
        }
        host.CaptureReading();
        switch ( action )
        {
            case "left":
                Layout.Dock( id, DockRegion.Left );
                break;
            case "right":
                Layout.Dock( id, DockRegion.Right );
                break;
            case "bottom":
                Layout.Dock( id, DockRegion.Bottom );
                break;
            case "float":
                Layout.Float( id );
                break;
            case "hide":
                Layout.Hide( id );
                break;
            case "pin":
                Layout.Pin( id, !Layout.IsPinned( id ) );
                break;
            case "show":
                Select( id );
                break;
        }
        if ( id == InspectorPane && action == "hide" && Layout.RegionFor( id ) == DockRegion.Right && Layout.Count( DockRegion.Right ) == 0 )
        {
            State.InspectorHidden = true;
            State.InspectorPinned = false;
        }
        UpdateDockRegions();
        host.Report( ControlsText.Format( ShellText.Panel, host.ToolTitle( id ), caption ) );
    }

    public void OpenOptions( IEnumerable<Control> commands, Control fallback )
    {
        if ( Layout is null )
            return;
        var menu = new ContextMenu();
        var actions = DockAction.All;
        foreach ( var id in Layout.PaneIds )
        {
            var parent = new MenuItem
            {
                Header = host.ToolTitle( id )
            };
            foreach ( var action in actions )
            {
                var item = new MenuItem
                {
                    Header = action.Caption( Layout.IsPinned( id ) ),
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
        if ( Layout is null )
            return;
        using ( _restoringDockLayout.Enter() )
        {
            Layout.RestoreProjectState( saved );
        }
        UpdateDockRegions();
    }
}
