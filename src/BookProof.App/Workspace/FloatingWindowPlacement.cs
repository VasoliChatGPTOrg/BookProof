namespace Vipl.BookProof.App.Workspace;

/// <summary>
/// Places a workspace's floating window where it last stood, or centered over the workspace, always within the current monitors'
/// work areas, and captures where it stands now. Shared by floating tool panes and the floating document (#579).
/// </summary>
internal static class FloatingWindowPlacement
{
    internal static IReadOnlyList<MonitorWorkArea> WorkAreas( Window owner ) =>
        [ .. owner.Screens.All.Select( screen => new MonitorWorkArea( screen.WorkingArea.X, screen.WorkingArea.Y, screen.WorkingArea.Width, screen.WorkingArea.Height, screen.Scaling ) ) ];

    internal static FloatingToolBounds Capture( Window window ) => new()
    {
        HasPosition = true,
        X = window.Position.X,
        Y = window.Position.Y,
        Width = window.ClientSize.Width > 0 ? window.ClientSize.Width : window.Width,
        Height = window.ClientSize.Height > 0 ? window.ClientSize.Height : window.Height,
        Scale = window.RenderScaling
    };

    internal static void Place( Window window, Window owner, FloatingToolBounds? saved, IReadOnlyList<MonitorWorkArea> screens )
    {
        var bounds = WorkspaceDockingState.NormalizeBounds( saved );
        if ( !bounds.HasPosition )
        {
            bounds.Width = StudioLayout.Floating( window, nameof( Window.Width ) );
            bounds.Height = StudioLayout.Floating( window, nameof( Window.Height ) );
            bounds.X = owner.Position.X + Math.Max( 0, ( owner.Bounds.Width - bounds.Width ) / 2 ) * owner.RenderScaling;
            bounds.Y = owner.Position.Y + Math.Max( 0, ( owner.Bounds.Height - bounds.Height ) / 2 ) * owner.RenderScaling;
        }
        bounds = WorkspaceDockingState.KeepReachable( bounds, screens );
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.MinWidth = Math.Min( StudioLayout.Floating( window, nameof( Window.MinWidth ) ), bounds.Width );
        window.MinHeight = Math.Min( StudioLayout.Floating( window, nameof( Window.MinHeight ) ), bounds.Height );
        window.Width = bounds.Width;
        window.Height = bounds.Height;
        window.Position = new( ( int ) Math.Round( bounds.X ), ( int ) Math.Round( bounds.Y ) );
    }
}
