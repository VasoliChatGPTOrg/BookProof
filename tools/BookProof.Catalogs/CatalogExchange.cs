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
            list.Append( CultureInfo.InvariantCulture, $"{index + 1}{Separator}{entry.Catalog.Name}.{entry.Key}{Separator}{Escaped( entry.English )}\n" );
        }
        return list.ToString();
    }

    /// <summary>
    /// Writes the answers, <c>number, tab, translation</c>, into the catalogs and returns how many. Refuses the whole answer
    /// with every problem in it, so no catalog is half written. A right-to-left language receives its isolates here.
    /// </summary>
    public static int Import( IEnumerable<InterfaceCatalog> catalogs, InterfaceLocale locale, string answer )
    {
        var entries = Missing( catalogs, locale );
        var lines = answer.ReplaceLineEndings( "\n" ).Split( '\n', StringSplitOptions.RemoveEmptyEntries );
        if ( lines.FirstOrDefault() != Identity( entries ) )
        {
            throw new InvalidDataException( "The answer belongs to another list. Export the missing entries again." );
        }
        List<string> problems = [];
        var translated = new Dictionary<Entry, string>();
        foreach ( var line in lines.Skip( 1 ) )
        {
            var parts = line.Split( Separator, 2 );
            if ( parts.Length < 2 || !int.TryParse( parts[ 0 ], NumberStyles.None, CultureInfo.InvariantCulture, out var number ) || number < 1 || number > entries.Length )
            {
                problems.Add( "No entry has the number of this line: " + line );
                continue;
            }
            var entry = entries[ number - 1 ];
            var text = Unescaped( parts[ 1 ] );
            text = locale.RightToLeft ? CatalogRules.Isolated( text ) : text;
            if ( string.IsNullOrWhiteSpace( text ) || !translated.TryAdd( entry, text ) )
            {
                problems.Add( $"{number} is empty or repeated" );
            }
            else if ( CatalogRules.Problem( entry.English, text, locale ) is { } problem )
            {
                problems.Add( $"{number} {entry.Catalog.Name}.{entry.Key} {problem}" );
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

    private static string Identity( ImmutableArray<Entry> entries ) => "#" + Convert.ToHexStringLower( SHA256.HashData( Encoding.UTF8.GetBytes(
        string.Join( '\n', entries.Select( entry => entry.Catalog.Name + Separator + entry.Key + Separator + entry.English ) ) ) ) )[ .. 16 ];

    private static string Escaped( string text ) => text.Replace( "\\", @"\\", StringComparison.Ordinal ).Replace( "\r", "", StringComparison.Ordinal )
        .Replace( "\n", "\\n", StringComparison.Ordinal ).Replace( "\t", "\\t", StringComparison.Ordinal );

    private static string Unescaped( string text )
    {
        var plain = new StringBuilder();
        for ( var index = 0; index < text.Length; index ++ )
        {
            var next = text[ index ] == '\\' && index + 1 < text.Length ? text[ ++ index ] : ( char? ) null;
            plain.Append( next switch
            {
                null => text[ index ],
                'n' => '\n',
                't' => '\t',
                _ => next.Value
            } );
        }
        return plain.ToString();
    }
}
