using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>Gives a placed command button a menu of commands; executing the button's command opens the menu beside it.</summary>
    private Button WithCommandMenu( Button button, params ( string Header, string Command )[] items )
    {
        var menu = new ContextMenu();
        foreach ( var ( header, command ) in items )
        {
            var item = new MenuItem
            {
                Header = header
            };
            Track( command, item );
            menu.Items.Add( item );
        }
        button.ContextMenu = menu;
        return button;
    }

    /// <summary>Opens the menu of the command's button that has focus or the pointer, or else of its first visible button.</summary>
    private void OpenCommandMenu( string id )
    {
        Button[] buttons = [ .. ( Commands.GetValueOrDefault( id ) ?? [] ).OfType<Button>().Where( button => button.ContextMenu is not null ) ];
        var button = buttons.FirstOrDefault( candidate => candidate.IsFocused || candidate.IsPointerOver ) ?? buttons.FirstOrDefault( candidate => candidate.IsEffectivelyVisible ) ?? buttons.FirstOrDefault();
        if ( button?.ContextMenu is { } menu )
        {
            menu.Open( button.IsEffectivelyVisible && TopLevel.GetTopLevel( button ) is not null ? button : _names.Find<Button>( "StudioApplicationMenu" )! );
        }
    }

    private Button SettingsButton( string title )
    {
        var choices = _runtime.ApplicationMenu.Commands( ApplicationMenuLayout.Settings );
        var settings = WithCommandMenu( Cmd( ApplicationMenuLayout.Settings, title, "settings" ),
            [ .. choices.Select( choice => ( choice.Label(), choice.Command ) ) ] );
        settings.Classes.Add( StudioClasses.ApplicationCommand );
        return settings;
    }

    private void RegisterCommandMenus() => _commandRouter.Register( [ "settings", "line-spacing", "heading", "text-color", "highlight" ], OpenCommandMenu );
}
