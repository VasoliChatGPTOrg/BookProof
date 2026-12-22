using Avalonia.Threading;

namespace Vipl.BookProof.App.Workspace;

/// <summary>Adapts the lifetime of this host's window to the shared docking layout.</summary>
public sealed class DockWorkspace : DockLayout<FloatingToolWindow>
{
    private readonly Window _owner;

    public DockWorkspace( Window owner, Grid coordinateRoot, IReadOnlyDictionary<DockRegion, TabControl> regions, params ( string Id, string Title, TabItem Tab, DockRegion Region )[] panes )
        : base( coordinateRoot, regions, panes )
    {
        _owner = owner;
        owner.Closing += ( _, args ) =>
        {
            SetClosing( !args.Cancel );
            Dispatcher.UIThread.Post( () =>
            {
                if ( owner.IsVisible )
                {
                    SetClosing( false );
                }
            } );
        };
        owner.Closed += ( _, _ ) => CloseFloatingTools();
    }

    /// <summary>
    /// Reads the monitors at an interval until the owner closes, since not every platform tells when one is removed, moved or rescaled,
    /// and reports that the floating tools were kept reachable on others than before.
    /// </summary>
    internal void WatchMonitors( TimeSpan interval, Action moved )
    {
        DispatcherTimer watch = new()
        {
            Interval = interval
        };
        watch.Tick += ( _, _ ) =>
        {
            if ( FollowMonitors( () => FloatingWindowPlacement.WorkAreas( _owner ) ) )
            {
                moved();
            }
        };
        _owner.Closed += ( _, _ ) => watch.Stop();
        watch.Start();
    }

    protected override FloatingToolWindow CreateWindow( string title, Control header, Control content, Func<FloatingToolWindow, bool> canClose )
    {
        FloatingToolWindow window = new( _owner, title, header, content );
        window.Closing += ( _, args ) =>
        {
            if ( !canClose( window ) )
            {
                args.Cancel = true;
            }
        };
        return window;
    }
}
