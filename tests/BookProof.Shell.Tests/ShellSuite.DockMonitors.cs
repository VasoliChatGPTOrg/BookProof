using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Vipl.BookProof.Shell.Docking;
using Xunit;
using static Vipl.BookProof.WorkspaceModel.WorkspaceDockingState;

namespace Vipl.BookProof.Shell.Tests;

public sealed partial class ShellSuite
{
    // #581 (TD-28). StudioWindow compared the monitors itself. A floating tool must come back when its monitor goes and stay where the
    // reader put it while the monitors are the same. A monitor that goes while the layout cannot change is noticed afterwards.
    [ AvaloniaFact( DisplayName = "Floating tools follow a change of the monitors once and miss none while the layout is locked" ) ]
    public void FollowsMonitors()
    {
        var locked = false;
        TabItem tab = new()
        {
            Content = new Border()
        };
        TabControl left = new()
        {
            Items = { tab }
        };
        TestDockLayout layout = new( left, ( FindPane, "Find", tab, DockRegion.Left ) )
        {
            CanModifyLayout = () => !locked
        };
        layout.Float( FindPane );
        var placed = Assert.IsType<TestFloatingTool>( layout.FloatingWindow( FindPane ) ).Placed;
        placed.Clear();
        MonitorWorkArea wide = new( 0, 0, 1920, 1080 );
        MonitorWorkArea small = new( 0, 0, 800, 600 );

        Assert.True( layout.FollowMonitors( () => [ wide ] ) );
        Assert.False( layout.FollowMonitors( () => [ new( 0, 0, 1920, 1080 ) ] ) );
        locked = true;
        Assert.False( layout.FollowMonitors( () => throw new InvalidOperationException( "The monitors were read" ) ) );
        locked = false;
        Assert.True( layout.FollowMonitors( () => [ small ] ) );
        Assert.Equal( [ wide, small ], placed );
    }

    private sealed class TestDockLayout( TabControl left, params ( string Id, string Title, TabItem Tab, DockRegion Region )[] panes )
        : DockLayout<TestFloatingTool>( new Grid(), new Dictionary<DockRegion, TabControl>
        {
            [ DockRegion.Left ] = left
        }, panes )
    {
        protected override TestFloatingTool CreateWindow( string title, Control header, Control content, Func<TestFloatingTool, bool> canClose ) => new();
    }

    private sealed class TestFloatingTool : ContentControl, IFloatingTool
    {
        /// <summary>The first monitor of each placement.</summary>
        internal List<MonitorWorkArea?> Placed { get; } = [];

        public event EventHandler? Activated;

        public void Activate() => Activated?.Invoke( this, EventArgs.Empty );

        public void ShowTool()
        {
        }

        public void Close()
        {
        }

        public void Release( Control content )
        {
        }

        public FloatingToolBounds CaptureBounds() => new();

        public void Place( FloatingToolBounds? saved, IReadOnlyList<MonitorWorkArea>? screens = null ) => Placed.Add( screens?[ 0 ] );
    }
}
