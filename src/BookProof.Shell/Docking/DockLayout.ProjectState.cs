using Vipl.BookProof.Core;

namespace Vipl.BookProof.Shell.Docking;

public abstract partial class DockLayout<TWindow> where TWindow : ContentControl, IFloatingTool
{
    private readonly Dictionary<DockRegion, List<string>> _logicalOrder = [];
    private readonly SuppressionScope _restoringProjectLayout = new();
    private int _layoutMutationDepth;

    // A smaller edition keeps saved slots without constructing tabs or floating windows for them.
    private readonly Dictionary<string, DockedToolState> _absentPanes = new( StringComparer.Ordinal );
    private readonly Dictionary<DockRegion, string> _absentSelections = [];

    public IDisposable BeginLayoutChange()
    {
        var notify = _layoutMutationDepth ++ == 0 && !_restoringProjectLayout.Suppressed;
        try
        {
            if ( notify )
            {
                LayoutChanging?.Invoke();
            }
        }
        catch
        {
            _layoutMutationDepth --;
            throw;
        }
        return new LayoutMutation( this );
    }

    private void EndLayoutChange()
    {
        if ( -- _layoutMutationDepth == 0 && !_restoringProjectLayout.Suppressed )
        {
            LayoutMutationCompleted?.Invoke();
        }
    }

    private sealed class LayoutMutation( DockLayout<TWindow> owner ) : IDisposable
    {
        private DockLayout<TWindow>? _owner = owner;

        public void Dispose()
        {
            var current = _owner;
            _owner = null;
            current?.EndLayoutChange();
        }
    }

    private List<string> LogicalOrderFor( DockRegion region )
    {
        if ( !_logicalOrder.TryGetValue( region, out var order ) )
        {
            _logicalOrder[ region ] = order = [];
        }

        return order;
    }

    private void NotifyLayoutChanged()
    {
        if ( !_restoringProjectLayout.Suppressed )
        {
            LayoutChanged?.Invoke();
        }
    }

    private IReadOnlyList<MonitorWorkArea> _monitors = [];

    /// <summary>
    /// Keeps the floating tools reachable when the monitors are others than at the last call; true when they are. Nothing is read while
    /// the layout cannot change, so a monitor that goes meanwhile is noticed by the next call.
    /// </summary>
    public bool FollowMonitors( Func<IReadOnlyList<MonitorWorkArea>> read )
    {
        if ( CanModifyLayout?.Invoke() == false )
            return false;
        var monitors = read();
        if ( monitors.SequenceEqual( _monitors ) )
            return false;

        _monitors = monitors;
        EnsureFloatingReachable( monitors );
        return true;
    }

    public void EnsureFloatingReachable( IReadOnlyList<MonitorWorkArea>? screens = null )
    {
        if ( CanModifyLayout?.Invoke() == false )
            return;
        foreach ( var pane in _panes.Values )
        {
            if ( pane.Floating is not { } window )
                continue;
            window.Place( window.CaptureBounds(), screens );
            pane.Bounds = window.CaptureBounds();
        }
    }

    public WorkspaceDockingState CaptureProjectState()
    {
        var state = new WorkspaceDockingState();
        foreach ( var ( id, saved ) in _absentPanes )
        {
            state.Panes[ id ] = new()
            {
                Region = saved.Region,
                Order = LogicalOrderFor( ( DockRegion ) saved.Region ).IndexOf( id ),
                Hidden = saved.Hidden,
                Floating = saved.Floating,
                Pinned = saved.Pinned,
                Bounds = saved.Bounds
            };
        }
        foreach ( var pane in _panes.Values.Where( pane => WorkspaceDockingState.KnownPane( pane.Id ) ) )
        {
            state.Panes[ pane.Id ] = new()
            {
                Region = ( ToolDockRegion ) pane.Region,
                Order = Math.Max( 0, LogicalOrderFor( pane.Region ).IndexOf( pane.Id ) ),
                Hidden = pane.Tab is null && pane.Floating is null,
                Floating = pane.Floating is not null,
                Pinned = pane.Pinned,
                Bounds = pane.Floating is { } window ? window.CaptureBounds() : WorkspaceDockingState.NormalizeBounds( pane.Bounds )
            };
        }
        foreach ( var region in _regions.Keys )
        {
            if ( ( _absentSelections.GetValueOrDefault( region ) ?? SelectedId( region ) ) is { } selected )
            {
                state.Selected[ ( ToolDockRegion ) region ] = selected;
            }
        }

        return WorkspaceDockingState.Normalize( state );
    }

    public void RestoreProjectState( WorkspaceDockingState? saved )
    {
        if ( CanModifyLayout?.Invoke() == false )
            return;
        var state = WorkspaceDockingState.Normalize( saved );
        var restoring = _restoringProjectLayout.Enter();
        try
        {
            foreach ( var pane in _panes.Values )
            {
                Detach( pane );
                if ( WorkspaceDockingState.IsModulePane( pane.Id ) && !state.Panes.ContainsKey( pane.Id ) )
                {
                    state.Panes[ pane.Id ] = new()
                    {
                        Region = ( ToolDockRegion ) pane.DefaultRegion,
                        Hidden = true,
                        Order = state.Panes.Count
                    };
                }
            }

            _absentPanes.Clear();
            foreach ( var order in _logicalOrder.Values )
            {
                order.Clear();
            }

            foreach ( var ( id, value ) in state.Panes.OrderBy( pair => pair.Value.Region ).ThenBy( pair => pair.Value.Order ).ThenBy( pair => pair.Key, StringComparer.Ordinal ) )
            {
                var region = ( DockRegion ) value.Region;
                LogicalOrderFor( region ).Add( id );
                if ( !_panes.TryGetValue( id, out var pane ) )
                {
                    _absentPanes.Add( id, value );
                    continue;
                }
                pane.Region = region;
                pane.Pinned = value.Pinned;
                pane.Bounds = WorkspaceDockingState.NormalizeBounds( value.Bounds );
            }
            foreach ( var ( region, order ) in _logicalOrder )
            {
                foreach ( var id in order.ToArray() )
                {
                    if ( !state.Panes[ id ].Hidden && _panes.TryGetValue( id, out var pane ) )
                    {
                        Dock( pane, region );
                    }
                }
            }

            foreach ( var ( id, value ) in state.Panes )
            {
                if ( value.Floating && _panes.TryGetValue( id, out var pane ) )
                {
                    Float( pane );
                }
            }

            RestoreProjectSelections( state );
        }
        finally
        {
            restoring.Dispose();
            UpdateRegions();
        }
    }

    public void RestoreProjectSelections( WorkspaceDockingState? saved )
    {
        var state = WorkspaceDockingState.Normalize( saved );
        _absentSelections.Clear();
        foreach ( var id in state.Selected.Values )
        {
            if ( _panes.TryGetValue( id, out var pane ) && pane.Tab?.IsVisible == true && !IsFloating( id ) )
            {
                _regions[ pane.Region ].SelectedItem = pane.Tab;
            }
        }

        foreach ( var tabs in _regions.Values.Where( tabs => tabs.SelectedItem is not TabItem { IsVisible: true } ) )
        {
            tabs.SelectedItem = tabs.Items.OfType<TabItem>().FirstOrDefault( tab => tab.IsVisible );
        }

        foreach ( var ( region, id ) in state.Selected )
        {
            if ( _absentPanes.ContainsKey( id ) )
            {
                _absentSelections[ ( DockRegion ) region ] = id;
            }
        }
    }
}
