using System.Collections.Immutable;
using System.Globalization;
using Vipl.BookProof.Preferences;

namespace Vipl.BookProof.Shell.Preferences;

/// <summary>
/// Persists the interface language at one settings path and applies it to the interface culture, and the number and date
/// formats that go with it to the formatting culture. Book language, validation of book content and saved book bytes do not
/// depend on it. The main window is built after it applies; a changed choice hands the open workspace to a window built in
/// the new language, so no window mixes two languages.
/// </summary>
public sealed class InterfaceLanguageSetting( string settingsPath )
{
    /// <summary>The operating system's cultures as they were before any choice applied, which System returns to.</summary>
    private CultureInfo SystemCulture { get; } = CultureInfo.CurrentUICulture;

    private CultureInfo SystemFormatting { get; } = CultureInfo.CurrentCulture;

    private static readonly Lazy<ImmutableArray<InterfaceLocale>> Shipped = new( () => [ .. InterfaceLocales.All.Where( HasCatalog ) ] );

    public const string EnglishTag = "en";
    public const string SerbianLatinTag = "sr-Latn-RS";
    public const string SerbianCyrillicTag = "sr-Cyrl-RS";

    private readonly PreferenceStore<InterfaceLanguage> _store = new( settingsPath, InterfaceLanguage.System, PreferenceJson.Default.InterfaceLanguage );

    /// <summary>
    /// The registered languages this edition has text for. A language ships in every catalog or in none, which the build
    /// checks, so the shell's own catalog speaks for all of them.
    /// </summary>
    public static ImmutableArray<InterfaceLocale> Available => Shipped.Value;

    public string SettingsPath => _store.FilePath;

    /// <summary>The saved language, or System when none is saved or it cannot be read.</summary>
    public InterfaceLanguage Saved => _store.Current;

    public Task StartLoading() => _store.StartLoading();

    /// <summary>Saves a choice; refuses a language without text, which would show English under another name.</summary>
    public void Choose( InterfaceLanguage language )
    {
        if ( language.Locale is { } locale && !Available.Contains( locale ) )
        {
            throw new ArgumentOutOfRangeException( nameof( language ), locale.Tag, null );
        }
        _store.Write( language );
    }

    /// <summary>
    /// The language the interface shows: the chosen one, or the one of the operating system, and English when this edition has
    /// no text for it.
    /// </summary>
    public static InterfaceLocale Shown( InterfaceLanguage language, CultureInfo system ) =>
        ( language.Locale ?? InterfaceLocales.ForCulture( system.Name ) ) is { } locale && Available.Contains( locale ) ? locale : InterfaceLocales.English;

    /// <summary>
    /// The interface culture of a language. System keeps the operating system's culture wherever it finds the right text
    /// itself; Serbian, for example, needs the script that its name leaves open.
    /// </summary>
    public static CultureInfo Culture( InterfaceLanguage language, CultureInfo system )
    {
        var shown = Shown( language, system );
        if ( language.Locale is not null )
            return shown.InterfaceCulture;
        return shown == InterfaceLocales.English || Finds( system, shown.InterfaceCulture ) ? system : shown.InterfaceCulture;
    }

    /// <summary>The culture of numbers and dates: the system's for System, otherwise the one that goes with the language.</summary>
    private static CultureInfo Formatting( InterfaceLanguage language, CultureInfo system ) =>
        language.Locale is null ? system : Shown( language, system ).FormattingCulture( system );

    /// <summary>The interface culture the saved language selects on this system.</summary>
    public CultureInfo SavedCulture => Culture( Saved, SystemCulture );

    /// <summary>The language the saved choice shows on this system.</summary>
    public InterfaceLocale ShownLocale => Shown( Saved, SystemCulture );

    /// <summary>What the language selector starts from.</summary>
    public InterfaceLanguageRequest Request => new( Saved, Shown( InterfaceLanguage.System, SystemCulture ), Available );

    /// <summary>Applies the saved language to the cultures of this process and to the direction and font of the running application.</summary>
    public void Apply()
    {
        // A culture set on the current thread belongs to the running command: it ends with that command's asynchronous flow, and
        // the next click would read the previous language again. The process-wide default reaches every later event, and the
        // flow's own culture changes only where something has set one.
        var ( language, formatting ) = ( SavedCulture, Formatting( Saved, SystemFormatting ) );
        InterfaceLanguageFiles.Show( ShownLocale, language );
        ( CultureInfo.DefaultThreadCurrentUICulture, CultureInfo.DefaultThreadCurrentCulture ) = ( language, formatting );
        if ( !CultureInfo.CurrentUICulture.Equals( language ) )
        {
            CultureInfo.CurrentUICulture = language;
        }
        if ( !CultureInfo.CurrentCulture.Equals( formatting ) )
        {
            CultureInfo.CurrentCulture = formatting;
        }
        if ( Application.Current is { } application )
        {
            InterfacePresentation.Apply( application, ShownLocale );
        }
    }

    private static bool HasCatalog( InterfaceLocale locale )
    {
        if ( locale == InterfaceLocales.English || InterfaceLanguageFiles.Cultures.Contains( locale.Catalog ) )
            return true;
        CultureInfo catalog;
        try
        {
            catalog = CultureInfo.GetCultureInfo( locale.Catalog );
        }
        catch ( CultureNotFoundException )
        {
            // #675: Windows can reject a catalog name such as la-CLASSIC even when another language is selected.
            return false;
        }
        return ShellText.Resources.GetResourceSet( catalog, createIfNotExists: true, tryParents: false ) is not null;
    }

    private static bool Finds( CultureInfo culture, CultureInfo wanted )
    {
        for ( var parent = culture; parent.Name.Length > 0; parent = parent.Parent )
        {
            if ( parent.Equals( wanted ) )
                return true;
        }
        return false;
    }
}
