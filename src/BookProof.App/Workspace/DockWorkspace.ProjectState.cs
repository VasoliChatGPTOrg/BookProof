namespace Vipl.BookProof.App.Workspace;

public sealed partial class DockWorkspace
{
    private readonly Dictionary<DockRegion, List<string>> _logicalOrder = [];
    private readonly SuppressionScope _restoringProjectLayout = new();
    private int _layoutMutationDepth;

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

    private sealed class LayoutMutation( DockWorkspace owner ) : IDisposable
    {
        private DockWorkspace? _owner = owner;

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

    private IReadOnlyList<MonitorWorkArea> WorkAreas() => _owner.Screens.All.Select( screen => new MonitorWorkArea( screen.WorkingArea.X, screen.WorkingArea.Y, screen.WorkingArea.Width, screen.WorkingArea.Height, screen.Scaling ) ).ToArray();

    private static FloatingToolBounds CaptureBounds( Window window ) => new()
    {
        HasPosition = true,
        X = window.Position.X,
        Y = window.Position.Y,
        Width = window.ClientSize.Width > 0 ? window.ClientSize.Width : window.Width,
        Height = window.ClientSize.Height > 0 ? window.ClientSize.Height : window.Height,
        Scale = window.RenderScaling
    };

    private void PlaceFloatingWindow( Window window, FloatingToolBounds? saved, IReadOnlyList<MonitorWorkArea>? screens = null )
    {
        var bounds = WorkspaceDockingState.NormalizeBounds( saved );
        if ( !bounds.HasPosition )
        {
            bounds.Width = StudioLayout.Floating( window, nameof( Window.Width ) );
            bounds.Height = StudioLayout.Floating( window, nameof( Window.Height ) );
            bounds.X = _owner.Position.X + Math.Max( 0, ( _owner.Bounds.Width - bounds.Width ) / 2 ) * _owner.RenderScaling;
            bounds.Y = _owner.Position.Y + Math.Max( 0, ( _owner.Bounds.Height - bounds.Height ) / 2 ) * _owner.RenderScaling;
        }
        bounds = WorkspaceDockingState.KeepReachable( bounds, screens ?? WorkAreas() );
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.MinWidth = Math.Min( StudioLayout.Floating( window, nameof( Window.MinWidth ) ), bounds.Width );
        window.MinHeight = Math.Min( StudioLayout.Floating( window, nameof( Window.MinHeight ) ), bounds.Height );
        window.Width = bounds.Width;
        window.Height = bounds.Height;
        window.Position = new( ( int ) Math.Round( bounds.X ), ( int ) Math.Round( bounds.Y ) );
    }

    public void EnsureFloatingReachable( IReadOnlyList<MonitorWorkArea>? screens = null )
    {
        if ( CanModifyLayout?.Invoke() == false )
            return;
        foreach ( var pane in _panes.Values )
        {
            if ( pane.Floating is { } window )
            {
                PlaceFloatingWindow( window, CaptureBounds( window ), screens );
                pane.Bounds = CaptureBounds( window );
            }
        }
    }

    public WorkspaceDockingState CaptureProjectState()
    {
        var state = new WorkspaceDockingState();
        foreach ( var pane in _panes.Values )
        {
            if ( !WorkspaceDockingState.KnownPane( pane.Id ) )
                continue;
            var region = pane.Region switch
            {
                DockRegion.Left => ToolDockRegion.Left,
                DockRegion.Right => ToolDockRegion.Right,
                _ => ToolDockRegion.Bottom
            };
            state.Panes[ pane.Id ] = new()
            {
                Region = region,
                Order = Math.Max( 0, LogicalOrderFor( pane.Region ).IndexOf( pane.Id ) ),
                Hidden = pane.Tab is null && pane.Floating is null,
                Floating = pane.Floating is not null,
                Pinned = pane.Pinned,
                Bounds = pane.Floating is { } window ? CaptureBounds( window ) : WorkspaceDockingState.NormalizeBounds( pane.Bounds )
            };
        }
        foreach ( var region in _regions.Keys )
        {
            if ( SelectedId( region ) is { } id )
            {
                state.Selected[ region switch
                {
                    DockRegion.Left => ToolDockRegion.Left,
                    DockRegion.Right => ToolDockRegion.Right,
                    _ => ToolDockRegion.Bottom
                } ] = id;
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
            }

            foreach ( var order in _logicalOrder.Values )
            {
                order.Clear();
            }

            foreach ( var ( id, value ) in state.Panes.OrderBy( pair => pair.Value.Region ).ThenBy( pair => pair.Value.Order ).ThenBy( pair => pair.Key, StringComparer.Ordinal ) )
            {
                if ( !_panes.TryGetValue( id, out var pane ) )
                    continue;
                pane.Region = value.Region switch
                {
                    ToolDockRegion.Left => DockRegion.Left,
                    ToolDockRegion.Right => DockRegion.Right,
                    _ => DockRegion.Bottom
                };
                LogicalOrderFor( pane.Region ).Add( id );
                pane.Pinned = value.Pinned;
                pane.Bounds = WorkspaceDockingState.NormalizeBounds( value.Bounds );
            }
            foreach ( var ( region, order ) in _logicalOrder )
            {
                foreach ( var id in order.ToArray() )
                {
                    if ( !state.Panes[ id ].Hidden )
                    {
                        Dock( _panes[ id ], region );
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
        foreach ( var ( region, id ) in state.Selected )
        {
            if ( _panes.TryGetValue( id, out var pane ) && pane.Tab?.IsVisible == true && !IsFloating( id ) )
            {
                _regions[ pane.Region ].SelectedItem = pane.Tab;
            }
        }

        foreach ( var tabs in _regions.Values )
        {
            if ( tabs.SelectedItem is not TabItem { IsVisible: true } )
            {
                tabs.SelectedItem = tabs.Items.OfType<TabItem>().FirstOrDefault( tab => tab.IsVisible );
            }
        }
    }
}
