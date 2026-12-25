using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Globalization;
using System.IO.Compression;

namespace Vipl.BookProof.Preferences;

/// <summary>
/// The interface languages that an application carries as one ZIP archive of language files (#521). The catalogs of every module
/// ask here for their entries, so 70 languages need neither a satellite assembly for each catalog nor a change of any module.
/// </summary>
public static class InterfaceLanguageFiles
{
    /// <summary>The application data under which the generated catalogs look for the texts.</summary>
    private const string TextsData = "BookProof.InterfaceTexts";

    private static readonly ConcurrentDictionary<string, Lazy<Dictionary<string, string>>> Loaded = new( StringComparer.OrdinalIgnoreCase );
    private static Func<Stream>? _archive;
    private static ( string Culture, string Catalog ) _shown = ( "", "" );

    /// <summary>The catalog cultures that the archive holds; none before <see cref="Install"/>.</summary>
    public static ImmutableHashSet<string> Cultures { get; private set; } = [];

    /// <summary>Offers the languages of an archive to every catalog. A language is read when its first text is needed.</summary>
    public static void Install( Func<Stream> archive )
    {
        if ( Interlocked.CompareExchange( ref _archive, archive, null ) is not null )
            return;
        using ZipArchive languages = new( archive() );
        Cultures = languages.Entries.Where( entry => entry.Name.EndsWith( InterfaceLanguageText.Extension, StringComparison.Ordinal ) )
            .Select( entry => Path.GetFileNameWithoutExtension( entry.Name ) )
            .ToImmutableHashSet( StringComparer.OrdinalIgnoreCase );
        AppContext.SetData( TextsData, ( Func<CultureInfo, string, string, string?> ) Find );
    }

    /// <summary>States which language an interface culture means where its name alone does not say so: zh-CN, or la for Classical Latin on Windows.</summary>
    public static void Show( InterfaceLocale locale, CultureInfo culture ) => _shown = ( culture.Name, locale.Catalog );

    /// <summary>Whether a language of the archive has text for a catalog.</summary>
    public static bool Holds( string culture, string catalog ) => Cultures.Contains( culture ) && Texts( culture ).Keys.Any( key => key.StartsWith( catalog + ".", StringComparison.Ordinal ) );

    /// <summary>The text of an entry in a culture or the nearest of its parents in the archive, or null.</summary>
    private static string? Find( CultureInfo culture, string catalog, string key )
    {
        for ( var parent = culture; parent.Name.Length > 0; parent = parent.Parent )
        {
            var language = parent.Name == _shown.Culture ? _shown.Catalog : parent.Name;
            if ( Cultures.Contains( language ) && Texts( language ).TryGetValue( $"{catalog}.{key}", out var text ) )
                return text;
        }
        return null;
    }

    private static Dictionary<string, string> Texts( string culture ) => Loaded.GetOrAdd( culture,
        static name => new( () =>
    {
        using ZipArchive languages = new( _archive!() );
        using StreamReader reader = new( languages.Entries.Single( entry => entry.Name.Equals( name + InterfaceLanguageText.Extension, StringComparison.OrdinalIgnoreCase ) ).Open() );
        return InterfaceLanguageText.Read( reader ).ToDictionary( StringComparer.Ordinal );
    } ) ).Value;
}
