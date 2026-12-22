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
        Place( id, button );
        return button;
    }

    /// <summary>Creates a menu item for a command, with a check mark when the command switches something on and off.</summary>
    public MenuItem CreateItem( string id, string label, bool check = false )
    {
        MenuItem item = new()
        {
            Header = label,
            Tag = id,
            ToggleType = check ? MenuItemToggleType.CheckBox : MenuItemToggleType.None
        };
        Place( id, item );
        return item;
    }

    private void Place( string id, Control control )
    {
        Track( id, control );
        if ( !attached() )
            return;
        CommandPlacements.Attach( id, control, execute );
        onRetire( () => placements[ id ].Remove( control ) );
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
        if ( !absent.Contains( id ) )
            return;
        control.IsEnabled = false;
        ToolTip.SetTip( control, notInstalled );
    }
}
