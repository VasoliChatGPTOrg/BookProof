using System.Globalization;
using Vipl.BookProof.Core;
using Vipl.BookProof.Shell.Routing;

namespace Vipl.BookProof.Shell.Docking;

public static class DockCommands
{
    public static void Register( CommandRouter router, Func<string, bool> contains, Func<string, string, Task> change, Func<string?> unavailable )
    {
        Register( router, WorkspaceDockingState.AdditionalPanes.Select( slot => slot.Id ).Where( contains ), change, unavailable );
    }

    public static void Register( CommandRouter router, IEnumerable<string> installed, Func<string, string, Task> change, Func<string?> unavailable )
    {
        var actions = DockAction.All;
        var permanent = WorkspaceDockingState.Defaults.Select( slot => slot.Id ).Where( id => !WorkspaceDockingState.StartsHidden( id ) );
        foreach ( var pane in permanent.Concat( installed.Where( WorkspaceDockingState.StartsHidden ) ) )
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
