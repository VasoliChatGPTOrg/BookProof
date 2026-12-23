using System.Collections.Immutable;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Shell.Preferences;

namespace Vipl.BookProof.Shell.Routing;

/// <summary>Shell owns the command identities. Each window supplies its appearance and document callbacks.</summary>
public static class AppearanceCommands
{
    private sealed record LanguageChoice( string Id, InterfaceLanguage Language, Func<string> Title );

    // The languages with a command of their own. Every other one is chosen in the selector, so a new language needs no command (#521).
    private static ImmutableArray<LanguageChoice> Languages { get; } =
    [
        new( "interface-language-system", InterfaceLanguage.System, () => ShellText.SystemInterfaceLanguage ),
        new( "interface-language-english", InterfaceLanguage.English, () => ShellText.EnglishInterfaceLanguage ),
        new( "interface-language-serbian", InterfaceLanguage.Serbian, () => ShellText.SerbianInterfaceLanguage ),
        new( "interface-language-serbian-cyrillic", InterfaceLanguage.SerbianCyrillic, () => ShellText.SerbianCyrillicInterfaceLanguage )
    ];

    public const string Paper = "paper-theme";

    /// <summary>Opens the list of every interface language this edition has text for (#521).</summary>
    public const string InterfaceLanguages = "interface-language";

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
        yield return new( InterfaceLanguages, ShellText.ChooseInterfaceLanguage, ShellText.InterfaceLanguageTitle );
        foreach ( var choice in Languages )
        {
            yield return new( choice.Id, choice.Title(), ShellText.InterfaceLanguageTitle );
        }
    }

    public static void Register( CommandRouter router, Action<AppearancePreference> chooseTheme,
        Action<InterfaceLanguage> chooseLanguage, Func<Task> selectLanguage, Func<Task> togglePaper )
    {
        foreach ( var theme in StudioThemes.Choices )
        {
            router.Register( theme.Command, () => chooseTheme( theme.Preference ) );
        }
        router.Register( InterfaceLanguages, selectLanguage );
        foreach ( var choice in Languages )
        {
            router.Register( choice.Id, () => chooseLanguage( choice.Language ) );
        }
        router.Register( Paper, togglePaper );
    }
}
