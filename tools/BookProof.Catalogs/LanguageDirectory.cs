using System.Collections.Immutable;
using System.Text;
using Vipl.BookProof.Preferences;

namespace Vipl.BookProof.Catalogs;

/// <summary>The folder with one text file for each language (#521). A file is read once and written after each change.</summary>
public sealed class LanguageDirectory( string path )
{
    private readonly Dictionary<string, SortedDictionary<string, ImmutableArray<KeyValuePair<string, string>>>> _languages = [];

    private string File( InterfaceLocale locale ) => Path.Combine( path, locale.Catalog + InterfaceLanguageText.Extension );

    /// <summary>The names of the catalogs that a language has text for.</summary>
    public IEnumerable<string> Catalogs( InterfaceLocale locale ) => Language( locale ).Keys;

    public ImmutableArray<KeyValuePair<string, string>> Entries( InterfaceLocale locale, string catalog ) => Language( locale ).GetValueOrDefault( catalog, [] );

    public void Write( InterfaceLocale locale, string catalog, ImmutableArray<KeyValuePair<string, string>> entries )
    {
        var language = Language( locale );
        language[ catalog ] = entries;
        StringBuilder text = new();
        foreach ( var ( name, lines ) in language )
        {
            foreach ( var ( key, translation ) in lines )
            {
                text.Append( InterfaceLanguageText.Line( name, key, translation ) );
            }
        }
        Directory.CreateDirectory( path );
        System.IO.File.WriteAllText( File( locale ), text.ToString() );
    }

    private SortedDictionary<string, ImmutableArray<KeyValuePair<string, string>>> Language( InterfaceLocale locale )
    {
        if ( _languages.TryGetValue( locale.Catalog, out var known ) )
            return known;
        SortedDictionary<string, ImmutableArray<KeyValuePair<string, string>>> language = new( StringComparer.Ordinal );
        _languages[ locale.Catalog ] = language;
        if ( !System.IO.File.Exists( File( locale ) ) )
            return language;
        using StreamReader reader = new( File( locale ) );
        foreach ( var catalog in InterfaceLanguageText.Read( reader ).GroupBy( entry => entry.Key[ .. entry.Key.IndexOf( '.' ) ],
            entry => KeyValuePair.Create( entry.Key[ ( entry.Key.IndexOf( '.' ) + 1 ) .. ], entry.Value ) ) )
        {
            language[ catalog.Key ] = [ .. catalog ];
        }
        return language;
    }
}
