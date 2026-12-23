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
        var layout = FindLayout( () => !locked );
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

    // #63. The palette or menu that asks for a floating window closes at the same time and returns the keyboard to the workspace. The
    // window that the reader floats is the active one nevertheless. A saved layout opens its windows and leaves the keyboard where it is.
    [ AvaloniaFact ]
    public void ActivatesFloatedWindow()
    {
        var layout = FindLayout();
        layout.Float( FindPane );
        Assert.Equal( 1, Activations( layout ) );
        layout.Float( FindPane );
        Assert.Equal( 2, Activations( layout ) );
        var saved = layout.CaptureProjectState();

        var restored = FindLayout();
        restored.RestoreProjectState( saved );
        Assert.True( restored.IsFloating( FindPane ) );
        Assert.Equal( 0, Activations( restored ) );
        return;

        static int Activations( TestDockLayout dock ) => Assert.IsType<TestFloatingTool>( dock.FloatingWindow( FindPane ) ).Activations;
    }

    /// <summary>A layout with one panel in its left region, which may change while <paramref name="unlocked"/> says so.</summary>
    private static TestDockLayout FindLayout( Func<bool>? unlocked = null )
    {
        TabItem tab = new()
        {
            Content = new Border()
        };
        TabControl left = new()
        {
            Items = { tab }
        };
        return new( left, ( FindPane, "Find", tab, DockRegion.Left ) )
        {
            CanModifyLayout = unlocked
        };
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

        internal int Activations { get; private set; }

        public event EventHandler? Activated;

        public void Activate()
        {
            Activations ++;
            Activated?.Invoke( this, EventArgs.Empty );
        }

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
