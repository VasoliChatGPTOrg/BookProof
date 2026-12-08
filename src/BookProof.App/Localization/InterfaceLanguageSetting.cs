using System.Globalization;

namespace Vipl.BookProof.App.Localization;

/// <summary>The language of BookProof's own interface. A book's language always comes from its documents.</summary>
public enum InterfaceLanguage
{
    System, English, Serbian
}

/// <summary>
/// Persists the interface language at one settings path and applies it to the interface culture. Number formatting, book
/// language, validation of book content and saved book bytes do not depend on it. The main window is built after it applies;
/// a changed choice hands the open workspace to a window built in the new language, so no window mixes two languages.
/// </summary>
internal sealed class InterfaceLanguageSetting( string settingsPath )
{
    /// <summary>The operating system's interface culture as it was before any choice applied, which System returns to.</summary>
    private CultureInfo SystemCulture { get; } = CultureInfo.CurrentUICulture;

    internal const string EnglishTag = "en";
    internal const string SerbianLatinTag = "sr-Latn-RS";
    private const string SerbianLanguageCode = "sr";

    internal static string DefaultSettingsPath { get; } = Path.Combine( Environment.GetFolderPath( Environment.SpecialFolder.LocalApplicationData ), "BookProof", "interface-language.json" );

    private readonly PreferenceStore<InterfaceLanguage> _store = PreferenceStore.Choice( settingsPath, InterfaceLanguage.System, PreferenceJson.Default.InterfaceLanguage );

    internal string SettingsPath => _store.FilePath;

    /// <summary>The saved language, or System when none is saved or it cannot be read.</summary>
    internal InterfaceLanguage Saved => _store.Current;

    internal Task StartLoading() => _store.StartLoading();

    internal void Choose( InterfaceLanguage language )
    {
        PreferenceFile.Validate( language );
        _store.Write( language );
    }

    /// <summary>
    /// The interface culture of a language. System keeps the operating system's interface language and shows
    /// Serbian in either script with the Latin catalog; languages without a catalog fall back to English.
    /// </summary>
    internal static CultureInfo Culture( InterfaceLanguage language, CultureInfo system )
    {
        PreferenceFile.Validate( language );
        return language switch
        {
            InterfaceLanguage.English => CultureInfo.GetCultureInfo( EnglishTag ),
            InterfaceLanguage.Serbian => CultureInfo.GetCultureInfo( SerbianLatinTag ),
            _ => system.TwoLetterISOLanguageName == SerbianLanguageCode ? CultureInfo.GetCultureInfo( SerbianLatinTag ) : system
        };
    }

    /// <summary>The interface culture the saved language selects on this system.</summary>
    internal CultureInfo SavedCulture => Culture( Saved, SystemCulture );

    /// <summary>Applies the saved language to the interface culture of this process.</summary>
    internal void Apply()
    {
        var culture = SavedCulture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentUICulture = culture;
    }
}
