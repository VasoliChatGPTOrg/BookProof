using System.Globalization;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App.Commands;

/// <summary>One dock operation. The palette, docking menu and router share its complete command ID.</summary>
internal sealed record DockAction( string Id, string Label, string Icon )
{
    internal string Command( string pane ) => $"tool:{Id}:{pane}";

    internal string Caption( bool pinned ) => Id == "pin" && pinned ? UiText.Unpin : Label;
}

internal static class DockCommands
{
    internal static ImmutableArray<DockAction> Actions => [
        new( "show", UiText.Show, "panels" ),
        new( "left", ShellText.DockLeft, "dock" ),
        new( "right", ShellText.DockRight, "dock" ),
        new( "bottom", ShellText.DockBottom, "dock" ),
        new( "float", UiText.Float, "float" ),
        new( "pin", UiText.Pin, "pin" ),
        new( "hide", UiText.Hide, "close" ) ];

    internal static void Register( CommandRouter router, ToolPanelLayout panels, Func<string, string, Task> change, Func<string?> unavailable )
    {
        var actions = Actions;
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
        var actions = Actions;
        foreach ( var pane in panes )
        {
            var name = title( pane ).ToLower( CultureInfo.CurrentUICulture );
            foreach ( var action in actions )
            {
                yield return new( action.Command( pane ), UiText.Format( UiText.ToolPanelAction, action.Label, name ), UiText.Panels, Icon: action.Icon );
            }
        }
    }
}
