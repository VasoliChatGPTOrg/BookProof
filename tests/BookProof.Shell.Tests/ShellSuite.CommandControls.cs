using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Vipl.BookProof.Shell.Routing;
using Vipl.BookProof.UI.Themes;
using Xunit;

namespace Vipl.BookProof.Shell.Tests;

public sealed partial class ShellSuite
{
    // #651. An editor rebuild retires temporary buttons without removing a permanent placement of the same command.
    [ AvaloniaFact ]
    public void RetiresOnlyEditorPlacements()
    {
        Dictionary<string, List<Control>> placements = [];
        List<Action> cleanup = [];
        List<string> executed = [];
        var attached = false;
        CommandPlacements routing = new( new( () => null, () => [] ), placements, ( _, name, _ ) => name );
        CommandControls commands = new( placements,
            id => new( id, id, "Edit", Tone: CommandTone.Danger ),
            new HashSet<string> { "absent" },
            "missing",
            () => attached,
            ( id, control ) => routing.Attach( id, control, executed.Add ),
            cleanup.Add );
        var permanent = commands.Create( "delete", "Delete" );
        Assert.Contains( StudioClasses.DangerCommand, permanent.Classes );
        var absent = commands.Create( "absent", "Absent" );
        Assert.False( absent.IsEnabled );
        Assert.Equal( "missing", ToolTip.GetTip( absent ) );
        attached = true;
        var temporary = Assert.IsType<ToggleButton>( commands.Create( "delete", "Delete", checkable: true ) );
        temporary.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Assert.Equal( "delete", Assert.Single( executed ) );
        Assert.Single( cleanup )();
        Assert.Same( permanent, Assert.Single( placements[ "delete" ] ) );
    }
}
