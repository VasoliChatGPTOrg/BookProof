using Vipl.BookProof.Shell.Preferences;
using Vipl.BookProof.Shell.Routing;
using Vipl.BookProof.UI.Themes;
using Xunit;

namespace Vipl.BookProof.Shell.Tests;

public sealed class AppearanceCommandTests
{
    // #646. The installed shell contributes localized commands and routes each stable ID to the current window.
    [ Fact ]
    public async Task AppearanceChoicesReachTheirOwnHandlers()
    {
        var commands = new ShellModule().Definitions.ToArray();
        CommandRouter.VerifyDefinitions( commands );
        var router = new CommandRouter( () => null, () => commands );
        var themes = new List<AppearancePreference>();
        var languages = new List<InterfaceLanguage>();
        var toggles = 0;
        var selections = 0;
        AppearanceCommands.Register( router, themes.Add, languages.Add, () =>
        {
            selections ++;
            return Task.CompletedTask;
        }, () =>
        {
            toggles ++;
            return Task.CompletedTask;
        } );

        string[] ids = [ "theme-light", "theme-dark", "theme-graphite", "theme-warm-light", "theme-system", "interface-language",
            "interface-language-system", "interface-language-english", "interface-language-serbian", "interface-language-serbian-cyrillic", "paper-theme" ];
        foreach ( var id in ids )
        {
            var command = Assert.Single( commands, item => item.Id == id );
            Assert.False( string.IsNullOrWhiteSpace( command.Title ) );
            Assert.Null( await router.ExecuteAsync( id ) );
        }

        Assert.Equal( [ AppearancePreference.Light, AppearancePreference.Dark, AppearancePreference.Graphite,
            AppearancePreference.WarmLight, AppearancePreference.System ], themes );
        Assert.Equal( [ InterfaceLanguage.System, InterfaceLanguage.English, InterfaceLanguage.Serbian, InterfaceLanguage.SerbianCyrillic ], languages );
        Assert.Equal( 1, toggles );
        // #521: the selector offers every language with text, also those without a command of their own.
        Assert.Equal( 1, selections );
    }
}
