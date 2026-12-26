using System.Globalization;
using Vipl.BookProof.Preferences;
using Vipl.BookProof.Shell.Preferences;
using Xunit;

namespace Vipl.BookProof.Shell.Tests;

// #675, run 2721. ChangedLanguageOutlivesItsCommand changes the process defaults while other tests read translated captions.
[ CollectionDefinition( DisableParallelization = true ) ]
public sealed class ProcessCultureCollection;

[ Collection<ProcessCultureCollection> ]
public sealed class InterfaceLanguageTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory( "bookproof-language-" );

    private string SettingsPath => Path.Combine( _folder.FullName, "interface-language.json" );

    public void Dispose() => _folder.Delete( true );

    // #60, #212 and #521: "persist the selected language". Files written before #521 hold the number of one of four choices.
    [ Theory ]
    [ InlineData( "0", null ) ]
    [ InlineData( "1", "en" ) ]
    [ InlineData( "2", "sr-Latn" ) ]
    [ InlineData( "3", "sr-Cyrl" ) ]
    [ InlineData( "\"system\"", null ) ]
    [ InlineData( "\"sr-Cyrl\"", "sr-Cyrl" ) ]
    [ InlineData( "\"it-IT\"", "la-x-vulgar" ) ]
    [ InlineData( "\"la\"", "la-x-classic" ) ]
    [ InlineData( "\"sr\"", "sr-Cyrl" ) ]
    [ InlineData( "4", null ) ]
    [ InlineData( "-1", null ) ]
    [ InlineData( "\"xx\"", null ) ]
    [ InlineData( "{}", null ) ]
    public void SavedChoicesKeepTheirMeaning( string file, string? tag )
    {
        File.WriteAllText( SettingsPath, file );
        Assert.Equal( tag, new InterfaceLanguageSetting( SettingsPath ).Saved.Locale?.Tag );
    }

    [ Fact ]
    public void ChoiceIsSavedAsItsTag()
    {
        InterfaceLanguageSetting setting = new( SettingsPath );
        setting.Choose( InterfaceLanguage.Tagged( "sr-Latn" ) );
        Assert.Equal( "\"sr-Latn\"", File.ReadAllText( SettingsPath ) );
        setting.Choose( InterfaceLanguage.System );
        Assert.Equal( "\"system\"", File.ReadAllText( SettingsPath ) );
        Assert.Equal( InterfaceLanguage.System, new InterfaceLanguageSetting( SettingsPath ).Saved );
    }

    // #521: "No ... silent English fallback for supported UI text": a language without catalogs is neither offered nor saved,
    // and a saved one that this edition lacks shows English while the choice stays.
    [ Fact ]
    public void LanguageWithoutTextIsRefused()
    {
        // The check names no language, so that it holds while translations arrive.
        var available = InterfaceLanguageSetting.Available.Select( locale => locale.Tag ).ToArray();
        Assert.Superset( new HashSet<string> { "en", "sr-Cyrl", "sr-Latn" }, available.ToHashSet() );
        var absent = InterfaceLocales.All.First( locale => !available.Contains( locale.Tag ) );
        InterfaceLanguageSetting setting = new( SettingsPath );
        Assert.Throws<ArgumentOutOfRangeException>( () => setting.Choose( InterfaceLanguage.Tagged( absent.Tag ) ) );
        Assert.False( File.Exists( SettingsPath ) );
        File.WriteAllText( SettingsPath, $"\"{absent.Tag}\"" );
        Assert.Equal( ( absent.Tag, "en" ), ( setting.Saved.Locale?.Tag, setting.ShownLocale.Tag ) );
        Assert.Equal( InterfaceLocales.English, InterfaceLanguageSetting.Shown( InterfaceLanguage.System, absent.InterfaceCulture ) );
    }

    // #675, Windows demo 2669: probing la-CLASSIC must not stop startup or rewrite a choice saved on another platform.
    [ Fact ]
    public void ClassicalLatinPreferenceSurvivesAnUnavailableCatalog()
    {
        const string saved = "\"la-x-classic\"";
        File.WriteAllText( SettingsPath, saved );
        var setting = new InterfaceLanguageSetting( SettingsPath );
        var requested = setting.Saved.Locale;
        Assert.NotNull( requested );
        Assert.Equal( "la-x-classic", requested.Tag );
        var shown = InterfaceLanguageSetting.Available.Contains( requested ) ? requested : InterfaceLocales.English;
        Assert.Equal( shown.InterfaceCulture, setting.SavedCulture );
        Assert.Equal( saved, File.ReadAllText( SettingsPath ) );
    }

    // #60 and #521. System shows Serbian in the script its culture means, whichever name the operating system uses.
    [ Theory ]
    [ InlineData( "sr", "sr-Cyrl-RS" ) ]
    [ InlineData( "sr-RS", "sr-Cyrl-RS" ) ]
    [ InlineData( "sr-Cyrl-BA", "sr-Cyrl-RS" ) ]
    [ InlineData( "sr-ME", "sr-Latn-RS" ) ]
    [ InlineData( "sr-Latn-ME", "sr-Latn-RS" ) ]
    [ InlineData( "de-DE", "de-DE" ) ]
    [ InlineData( "it-IT", "it-IT" ) ]
    public void SystemCultureSelectsItsCatalog( string system, string expected ) =>
        Assert.Equal( expected, InterfaceLanguageSetting.Culture( InterfaceLanguage.System, CultureInfo.GetCultureInfo( system ) ).Name );

    // #212 and #521: "switch all open UI surfaces immediately". The command that changes the language is asynchronous, and a
    // culture set on its thread ended with it: the next event read its text in the previous language.
    [ Fact ]
    public void ChangedLanguageOutlivesItsCommand()
    {
        var ( language, formatting ) = ( CultureInfo.DefaultThreadCurrentUICulture, CultureInfo.DefaultThreadCurrentCulture );
        InterfaceLanguageSetting setting = new( SettingsPath );
        setting.Choose( InterfaceLanguage.SerbianCyrillic );
        var ( later, formats ) = ( "", "" );
        try
        {
            // A thread that inherits no culture from the runner, as the one that runs the application.
            Thread events = new( () =>
            {
                CommandAsync().GetAwaiter().GetResult();
                ( later, formats ) = ( CultureInfo.CurrentUICulture.Name, CultureInfo.CurrentCulture.Name );
            } );
            events.UnsafeStart();
            events.Join();
        }
        finally
        {
            ( CultureInfo.DefaultThreadCurrentUICulture, CultureInfo.DefaultThreadCurrentCulture ) = ( language, formatting );
        }
        Assert.Equal( ( "sr-Cyrl-RS", "sr-Cyrl-RS" ), ( later, formats ) );
        return;

        async Task CommandAsync()
        {
            setting.Apply();
            await Task.CompletedTask;
        }
    }
}
