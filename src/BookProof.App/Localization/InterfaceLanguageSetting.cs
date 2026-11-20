using System.Globalization;

namespace BookProof.App.Localization;

/// <summary>The language of BookProof's own interface. A book's language always comes from its documents.</summary>
public enum InterfaceLanguage
{
    System, English, Serbian
}

/// <summary>
/// Persists the interface language at one settings path and applies it to the interface culture before the main
/// window is built. Number formatting, book language, validation of book content and saved book bytes do not depend
/// on it. A changed choice applies when BookProof starts again, so an open workspace never mixes two languages.
/// </summary>
internal sealed class InterfaceLanguageSetting( string settingsPath )
{
    internal const string EnglishTag = "en";
    internal const string SerbianLatinTag = "sr-Latn-RS";
    private const string SerbianLanguageCode = "sr";

    internal static string DefaultSettingsPath { get; } = Path.Combine( Environment.GetFolderPath( Environment.SpecialFolder.LocalApplicationData ), "BookProof", "interface-language.json" );

    internal string SettingsPath => settingsPath;

    /// <summary>The saved language, or System when none is saved or it cannot be read.</summary>
    internal InterfaceLanguage Saved => PreferenceFile.Read( settingsPath, InterfaceLanguage.System );

    internal void Choose( InterfaceLanguage language ) => PreferenceFile.Write( settingsPath, language );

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

    /// <summary>Applies the saved language to the interface culture of this process.</summary>
    internal void Apply()
    {
        var culture = Culture( Saved, CultureInfo.CurrentUICulture );
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentUICulture = culture;
    }
}
