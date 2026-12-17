using Avalonia.Controls.Primitives;
using Avalonia.Layout;

namespace Vipl.BookProof.Shell.Routing;

/// <summary>Creates consistent command placements before startup and during editor rebuilds.</summary>
public sealed class CommandControls( Dictionary<string, List<Control>> placements,
    Func<string, CommandDefinition?> definition,
    IReadOnlySet<string> absent,
    string notInstalled,
    Func<bool> attached,
    Action<string> execute,
    Action<Action> onRetire )
{
    public Button Create( string id, string label, string? icon = null, bool primary = false, bool checkable = false )
    {
        var command = definition( id );
        var button = checkable ? new ToggleButton() : new Button();
        button.Tag = id;
        button.VerticalAlignment = VerticalAlignment.Center;
        button.Classes.Add( StudioClasses.CommandSurface );
        button.Classes.Add( primary ? StudioClasses.Primary : StudioClasses.Command );
        var tone = command?.Tone switch
        {
            CommandTone.Accent => StudioClasses.AccentCommand,
            CommandTone.Success => StudioClasses.SuccessCommand,
            CommandTone.Danger => StudioClasses.DangerCommand,
            _ => null
        };
        if ( tone is not null )
        {
            button.Classes.Add( tone );
        }

        button.Content = icon is null ? Text( label ) : Row( Glyph( icon ), Text( label ) );
        Describe( button, label );
        ToolTip.SetTip( button, Tip( command, label ) );
        Track( id, button );
        if ( !attached() )
            return button;
        CommandPlacements.Attach( id, button, execute );
        onRetire( () => placements[ id ].Remove( button ) );
        return button;
    }

    public static string Tip( CommandDefinition? command, string label ) => command?.Shortcut?.ToString() is { Length: > 0 } shortcut
        ? ControlsText.Format( ShellText.CommandWithShortcut, label, shortcut )
        : label;

    public void Track( string id, Control control )
    {
        if ( !placements.TryGetValue( id, out var list ) )
        {
            placements[ id ] = list = [];
        }

        list.Add( control );
        if ( absent.Contains( id ) )
        {
            control.IsEnabled = false;
            ToolTip.SetTip( control, notInstalled );
        }
    }
}
