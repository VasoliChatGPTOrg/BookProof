using System.Collections.Immutable;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Shell.Preferences;

namespace Vipl.BookProof.Shell.Routing;

/// <summary>Shell owns the command identities. Each window supplies its appearance and document callbacks.</summary>
public static class AppearanceCommands
{
    private sealed record LanguageChoice( string Id, InterfaceLanguage Language, Func<string> Title, Func<string> MenuTitle );

    private static ImmutableArray<LanguageChoice> Languages { get; } =
    [
        new( "interface-language-system", InterfaceLanguage.System, () => ShellText.SystemInterfaceLanguage, () => ShellText.System ),
        new( "interface-language-english", InterfaceLanguage.English, () => ShellText.EnglishInterfaceLanguage, () => ShellText.EnglishLanguageName ),
        new( "interface-language-serbian", InterfaceLanguage.Serbian, () => ShellText.SerbianInterfaceLanguage, () => ShellText.SerbianLanguageName ),
        new( "interface-language-serbian-cyrillic", InterfaceLanguage.SerbianCyrillic, () => ShellText.SerbianCyrillicInterfaceLanguage, () => ShellText.SerbianCyrillicLanguageName )
    ];

    public const string Paper = "paper-theme";

    internal static IEnumerable<MenuPlacement> LanguageMenu => Languages.Select( ( choice, index ) =>
        new MenuPlacement( ApplicationMenuSection.Settings, choice.Id, 40 + index * 10,
            () => ControlsText.Format( ShellText.SettingsChoice, ShellText.InterfaceLanguageTitle, choice.MenuTitle() ) ) );

    internal static IEnumerable<CommandDefinition> Definitions()
    {
        foreach ( var ( id, preference ) in StudioThemes.Choices )
        {
            var ( title, icon ) = preference switch
            {
                AppearancePreference.Light => ( ShellText.LightTheme, "light" ),
                AppearancePreference.Dark => ( ShellText.DarkTheme, "dark" ),
                AppearancePreference.Graphite => ( ShellText.Graphite, "dark" ),
                AppearancePreference.WarmLight => ( ShellText.WarmLight, "light" ),
                AppearancePreference.System => ( ShellText.SystemTheme, "system-theme" ),
                _ => throw new InvalidOperationException( id )
            };
            yield return new( id, title, ShellText.Appearance, Icon: icon );
        }
        yield return new( Paper, ShellText.ToggleDarkDocumentPaper, ShellText.Appearance );
        foreach ( var choice in Languages )
        {
            yield return new( choice.Id, choice.Title(), ShellText.InterfaceLanguageTitle );
        }
    }

    public static void Register( CommandRouter router, Action<AppearancePreference> chooseTheme,
        Action<InterfaceLanguage> chooseLanguage, Func<Task> togglePaper )
    {
        foreach ( var theme in StudioThemes.Choices )
        {
            router.Register( theme.Command, () => chooseTheme( theme.Preference ) );
        }
        foreach ( var choice in Languages )
        {
            router.Register( choice.Id, () => chooseLanguage( choice.Language ) );
        }
        router.Register( Paper, togglePaper );
    }
}
