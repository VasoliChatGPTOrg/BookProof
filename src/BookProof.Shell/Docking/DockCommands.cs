using System.Globalization;
using Vipl.BookProof.Core;
using Vipl.BookProof.Shell.Routing;

namespace Vipl.BookProof.Shell.Docking;

public static class DockCommands
{
    public static void Register( CommandRouter router, Func<string, bool> contains, Func<string, string, Task> change, Func<string?> unavailable )
    {
        var actions = DockAction.All;
        var installed = WorkspaceDockingState.Defaults.Where( slot => !WorkspaceDockingState.StartsHidden( slot.Id ) || contains( slot.Id ) );
        foreach ( var ( pane, _ ) in installed )
        {
            foreach ( var action in actions )
            {
                router.Register( action.Command( pane ), () => change( action.Id, pane ), unavailable );
            }
        }
    }

    public static IEnumerable<CommandDefinition> Definitions( IEnumerable<string> panes, Func<string, string> title, string category )
    {
        var actions = DockAction.All;
        foreach ( var pane in panes )
        {
            var name = title( pane ).ToLower( CultureInfo.CurrentUICulture );
            foreach ( var action in actions )
            {
                yield return new( action.Command( pane ), ControlsText.Format( ShellText.ToolPanelAction, action.Label, name ), category, Icon: action.Icon );
            }
        }
    }
}
