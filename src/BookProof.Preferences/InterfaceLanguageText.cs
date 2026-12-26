using System.Text;

namespace Vipl.BookProof.Preferences;

/// <summary>
/// The text file of one interface language (#521): a line for each entry with its catalog and key, a tab and its text. A line
/// break in a text is written as \n, a tab as \t and a backslash as \\.
/// </summary>
public static class InterfaceLanguageText
{
    public const string Extension = ".txt";
    private const char Separator = '\t';

    /// <summary>The entries of a file in their order, each under <c>Catalog.Key</c>.</summary>
    public static IEnumerable<KeyValuePair<string, string>> Read( TextReader reader )
    {
        while ( reader.ReadLine() is { } line )
        {
            if ( line.Split( Separator, 2 ) is [ var key, var text ] )
            {
                yield return new( key, Unescaped( text ) );
            }
        }
    }

    public static string Line( string catalog, string key, string text ) => $"{catalog}.{key}{Separator}{Escaped( text )}\n";

    public static string Escaped( string text ) => text.Replace( "\\", @"\\", StringComparison.Ordinal ).Replace( "\r", "", StringComparison.Ordinal )
        .Replace( "\n", "\\n", StringComparison.Ordinal ).Replace( "\t", "\\t", StringComparison.Ordinal );

    public static string Unescaped( string text )
    {
        if ( !text.Contains( '\\' ) )
            return text;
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
