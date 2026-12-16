using System.Globalization;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App.Commands;

internal static class DockCommands
{
    internal static void Register( CommandRouter router, ToolPanelLayout panels, Func<string, string, Task> change, Func<string?> unavailable )
    {
        var actions = DockAction.All;
        var installed = WorkspaceDockingState.Defaults.Where( slot => !WorkspaceDockingState.StartsHidden( slot.Id ) || panels.Contains( slot.Id ) );
        foreach ( var ( pane, _ ) in installed )
        {
            foreach ( var action in actions )
            {
                router.Register( action.Command( pane ), () => change( action.Id, pane ), unavailable );
            }
        }
    }

    internal static IEnumerable<CommandDefinition> Definitions( IEnumerable<string> panes, Func<string, string> title )
    {
        var actions = DockAction.All;
        foreach ( var pane in panes )
        {
            var name = title( pane ).ToLower( CultureInfo.CurrentUICulture );
            foreach ( var action in actions )
            {
                yield return new( action.Command( pane ), UiText.Format( ShellText.ToolPanelAction, action.Label, name ), UiText.Panels, Icon: action.Icon );
            }
        }
    }
}
