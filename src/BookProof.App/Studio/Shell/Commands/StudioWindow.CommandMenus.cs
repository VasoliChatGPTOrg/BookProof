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

    /// <summary>The header's settings button, whose menu holds the appearance, interface language and view preferences.</summary>
    private static ( string Label, string Id )[] SettingsChoices() =>
    [
        ( UiText.Format( UiText.SettingsChoice, UiText.Theme, UiText.Light ), "theme-light" ),
        ( UiText.Format( UiText.SettingsChoice, UiText.Theme, UiText.Dark ), "theme-dark" ),
        ( UiText.Format( UiText.SettingsChoice, UiText.Theme, UiText.System ), "theme-system" ),
        ( UiText.Format( UiText.SettingsChoice, UiText.InterfaceLanguageTitle, UiText.System ), "interface-language-system" ),
        ( UiText.Format( UiText.SettingsChoice, UiText.InterfaceLanguageTitle, UiText.EnglishLanguageName ), "interface-language-english" ),
        ( UiText.Format( UiText.SettingsChoice, UiText.InterfaceLanguageTitle, UiText.SerbianLanguageName ), "interface-language-serbian" ),
        ( UiText.Format( UiText.SettingsChoice, UiText.InterfaceLanguageTitle, UiText.SerbianCyrillicLanguageName ), "interface-language-serbian-cyrillic" ),
        ( UiText.DocumentViewPreferences, "document-view-preferences" ),
        ( UiText.CodeAndSplitPreferences, "source-view-preferences" )
    ];

    private void RegisterCommandMenus() => _commandRouter.Register( [ "settings", "line-spacing", "heading", "text-color", "highlight" ], OpenCommandMenu );
}
