using System.Globalization;

namespace Vipl.BookProof.App.Localization;

/// <summary>
/// The language of BookProof's own interface. A book's language always comes from its documents. Serbian is the Latin script,
/// as it was before Serbian Cyrillic was added (#521); members keep their saved numbers, so new ones go last.
/// </summary>
public enum InterfaceLanguage
{
    System, English, Serbian, SerbianCyrillic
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
    internal const string SerbianCyrillicTag = "sr-Cyrl-RS";
    private const string SerbianLanguageCode = "sr";
    private const string CyrillicScriptSubtag = "Cyrl";
    private const string LatinScriptSubtag = "Latn";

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
    /// The interface culture of a language. System keeps the operating system's interface language, shows Serbian in the script
    /// it is written in there (<see cref="SystemSerbianTag"/>) and falls back to English for languages without a catalog.
    /// </summary>
    internal static CultureInfo Culture( InterfaceLanguage language, CultureInfo system )
    {
        PreferenceFile.Validate( language );
        return language switch
        {
            InterfaceLanguage.English => CultureInfo.GetCultureInfo( EnglishTag ),
            InterfaceLanguage.Serbian => CultureInfo.GetCultureInfo( SerbianLatinTag ),
            InterfaceLanguage.SerbianCyrillic => CultureInfo.GetCultureInfo( SerbianCyrillicTag ),
            _ => system.TwoLetterISOLanguageName == SerbianLanguageCode ? CultureInfo.GetCultureInfo( SystemSerbianTag( system ) ) : system
        };
    }

    /// <summary>
    /// The Serbian catalog of a Serbian system culture: the script its name states (sr-Cyrl-RS, sr-Latn-ME), otherwise the script
    /// of its name in its own language, since sr and sr-RS mean Cyrillic with ICU and Latin on Windows. Latin when neither tells.
    /// </summary>
    private static string SystemSerbianTag( CultureInfo system )
    {
        var subtags = system.Name.Split( '-' );
        if ( subtags.Contains( CyrillicScriptSubtag, StringComparer.OrdinalIgnoreCase ) )
            return SerbianCyrillicTag;
        if ( subtags.Contains( LatinScriptSubtag, StringComparer.OrdinalIgnoreCase ) )
            return SerbianLatinTag;
        return system.NativeName.FirstOrDefault( char.IsLetter ) is >= '\u0400' and <= '\u04FF' ? SerbianCyrillicTag : SerbianLatinTag;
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
