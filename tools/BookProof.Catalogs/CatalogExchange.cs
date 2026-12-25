using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Vipl.BookProof.Preferences;

namespace Vipl.BookProof.Catalogs;

/// <summary>
/// The text that a translator still has to write for a language, as one numbered list, and its way back into the catalogs
/// (#521). An answer repeats only the number, not the key or the English text. The first line identifies the list, so that
/// an answer never lands on entries that have changed since.
/// </summary>
public static class CatalogExchange
{
    private const char Separator = '\t';

    private sealed record Entry( InterfaceCatalog Catalog, string Key, string English );

    /// <summary>The list of the missing entries: number, key and English text, one entry a line.</summary>
    public static string Export( IEnumerable<InterfaceCatalog> catalogs, InterfaceLocale locale )
    {
        var entries = Missing( catalogs, locale );
        var list = new StringBuilder( Identity( entries ) ).Append( '\n' );
        foreach ( var ( index, entry ) in entries.Index() )
        {
            list.Append( CultureInfo.InvariantCulture,
                $"{index + 1}{Separator}{entry.Catalog.Name}.{entry.Key}{Separator}{InterfaceLanguageText.Escaped( entry.English )}\n" );
        }
        return list.ToString();
    }

    /// <summary>
    /// Writes the answers, <c>number, tab, translation</c>, into the language file and returns how many. Refuses the whole answer
    /// with every problem in it, so no language is half written. A right-to-left language receives its isolates here.
    /// </summary>
    public static int Import( IEnumerable<InterfaceCatalog> catalogs, InterfaceLocale locale, string answer )
    {
        var entries = Missing( catalogs, locale );
        if ( Lines( answer ).FirstOrDefault() != Identity( entries ) )
        {
            throw new InvalidDataException( "The answer belongs to another list. Export the missing entries again." );
        }
        return Import( locale, Lines( answer )[ 1 .. ], entries.Index().ToDictionary( item => Number( item.Index + 1 ), Entry? ( item ) => item.Item ) );
    }

    /// <summary>
    /// The same for an answer to an earlier list, by number or by <c>Catalog.Key</c>. A translation whose English text is gone or
    /// has changed since is left out, so that the next list asks for it.
    /// </summary>
    public static int Import( IEnumerable<InterfaceCatalog> catalogs, InterfaceLocale locale, string answer, string list )
    {
        var current = Current( catalogs );
        var places = new Dictionary<string, Entry?>( StringComparer.Ordinal );
        foreach ( var listed in Listed( list ) )
        {
            places[ listed.Number ] = places[ listed.Name ] = current.GetValueOrDefault( listed.Name ) is { } entry && Same( entry, listed.English ) ? entry : null;
        }
        var lines = Lines( answer );
        var identified = lines is [ [ '#', .. ], .. ];
        if ( identified ? lines[ 0 ] != Lines( list )[ 0 ] : lines.Any( line => char.IsAsciiDigit( line[ 0 ] ) ) )
        {
            throw new InvalidDataException( "The answer belongs to another list." );
        }
        return Import( locale, identified ? lines[ 1 .. ] : lines, places );
    }

    /// <summary>What an earlier list no longer says: entries that are new, gone or have another English text.</summary>
    public static ImmutableArray<string> Changes( IEnumerable<InterfaceCatalog> catalogs, string list )
    {
        var current = Current( catalogs );
        var listed = Listed( list ).ToDictionary( entry => entry.Name, entry => entry.English, StringComparer.Ordinal );
        return
        [
            .. current.Where( entry => !listed.ContainsKey( entry.Key ) && !string.IsNullOrWhiteSpace( entry.Value.English ) ).Select( entry => $"new {entry.Key}" ),
            .. listed.Keys.Where( name => !current.ContainsKey( name ) ).Select( name => $"gone {name}" ),
            .. listed.Where( entry => current.TryGetValue( entry.Key, out var now ) && !Same( now, entry.Value ) ).Select( entry => $"changed {entry.Key}" )
        ];
    }

    private static int Import( InterfaceLocale locale, IEnumerable<string> lines, Dictionary<string, Entry?> places )
    {
        List<string> problems = [];
        var translated = new Dictionary<Entry, string>();
        foreach ( var line in lines )
        {
            var parts = line.Split( Separator, 2 );
            if ( parts.Length < 2 || !places.TryGetValue( parts[ 0 ], out var place ) )
            {
                problems.Add( "No entry has the number of this line: " + line );
                continue;
            }
            if ( place is not { } entry )
                continue;
            var text = InterfaceLanguageText.Unescaped( parts[ 1 ] );
            text = locale.RightToLeft ? CatalogRules.Isolated( text ) : text;
            if ( string.IsNullOrWhiteSpace( text ) != string.IsNullOrWhiteSpace( entry.English ) || !translated.TryAdd( entry, text ) )
            {
                problems.Add( $"{parts[ 0 ]} is empty or repeated" );
            }
            else if ( CatalogRules.Problem( entry.English, text, locale ) is { } problem )
            {
                problems.Add( $"{parts[ 0 ]} {entry.Catalog.Name}.{entry.Key} {problem}" );
            }
        }
        if ( problems.Count > 0 )
        {
            throw new InvalidDataException( string.Join( '\n', problems ) );
        }
        foreach ( var catalog in translated.GroupBy( pair => pair.Key.Catalog ) )
        {
            var all = catalog.Key.Entries( locale ).ToDictionary( StringComparer.Ordinal );
            foreach ( var ( entry, text ) in catalog )
            {
                all[ entry.Key ] = text;
            }
            catalog.Key.Write( locale, all );
        }
        return translated.Count;
    }

    private static ImmutableArray<Entry> Missing( IEnumerable<InterfaceCatalog> catalogs, InterfaceLocale locale ) =>
        [ .. catalogs.SelectMany( catalog => CatalogRules.Missing( catalog, locale ).Select( entry => new Entry( catalog, entry.Key, entry.Value ) ) ) ];

    /// <summary>Every English entry under <c>Catalog.Key</c>.</summary>
    private static Dictionary<string, Entry> Current( IEnumerable<InterfaceCatalog> catalogs ) =>
        catalogs.SelectMany( catalog => catalog.English().Select( entry => new Entry( catalog, entry.Key, entry.Value ) ) ).ToDictionary( entry => $"{entry.Catalog.Name}.{entry.Key}", StringComparer.Ordinal );

    private static IEnumerable<( string Number, string Name, string English )> Listed( string list ) =>
        Lines( list )
            .Skip( 1 )
            .Select( line => line.Split( Separator, 3 ) )
            .Select( parts => ( parts[ 0 ], parts[ 1 ], parts[ 2 ] ) );

    private static bool Same( Entry entry, string escaped ) => InterfaceLanguageText.Escaped( entry.English ) == escaped;

    private static string Number( int number ) => number.ToString( CultureInfo.InvariantCulture );

    private static string[] Lines( string text ) => text.ReplaceLineEndings( "\n" ).Split( '\n', StringSplitOptions.RemoveEmptyEntries );

    private static string Identity( ImmutableArray<Entry> entries ) => "#" + Convert.ToHexStringLower( SHA256.HashData( Encoding.UTF8.GetBytes(
        string.Join( '\n', entries.Select( entry => entry.Catalog.Name + Separator + entry.Key + Separator + entry.English ) ) ) ) )[ .. 16 ];
}
