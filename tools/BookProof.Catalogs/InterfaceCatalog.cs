using System.Collections.Immutable;
using System.Xml.Linq;
using Vipl.BookProof.Preferences;

namespace Vipl.BookProof.Catalogs;

/// <summary>One neutral catalog of the sources, with the path that its satellites share: <c>UiText</c> for <c>UiText.resx</c>.</summary>
public sealed record InterfaceCatalog( string Name, string Stem, LanguageDirectory Languages )
{
    private const string Extension = ".resx";

    /// <summary>Build output folders, whose copies of a catalog are not sources.</summary>
    internal static readonly string[] BuildOutputFolders = [ "bin", "obj" ];

    /// <summary>Every neutral catalog under a source directory, in the order of their names.</summary>
    public static ImmutableArray<InterfaceCatalog> All( string sourceDirectory )
    {
        LanguageDirectory languages = new( Path.Combine( sourceDirectory, "..", "languages" ) );
        return
        [
            .. Directory.EnumerateFiles( sourceDirectory, "*" + Extension, SearchOption.AllDirectories )
                .Where( path => !Path.GetRelativePath( sourceDirectory, path ).Split( Path.DirectorySeparatorChar ).Intersect( BuildOutputFolders ).Any() )
                .Select( path => new InterfaceCatalog( Path.GetFileNameWithoutExtension( path ), path[ .. ^ Extension.Length ], languages ) )
                .Where( catalog => !catalog.Name.Contains( '.' ) )
                .OrderBy( catalog => catalog.Name, StringComparer.Ordinal )
        ];
    }

    /// <summary>The entries in the order of the file.</summary>
    public ImmutableArray<KeyValuePair<string, string>> English() => Read( Stem + Extension );

    /// <summary>The entries of a language; empty when the catalog has none. Serbian is a resource of the module, as English is.</summary>
    public ImmutableArray<KeyValuePair<string, string>> Entries( InterfaceLocale locale ) =>
        locale == InterfaceLocales.English ? English()
            : Path.Exists( $"{Stem}.{locale.Catalog}{Extension}" ) ? Read( $"{Stem}.{locale.Catalog}{Extension}" )
            : Languages.Entries( locale, Name );

    /// <summary>Writes the text of a language in the order of the English entries; one without a translation is left out.</summary>
    public void Write( InterfaceLocale locale, IReadOnlyDictionary<string, string> translations ) =>
        Languages.Write( locale,
            Name,
            [ .. English().Where( entry => translations.ContainsKey( entry.Key ) ).Select( entry => KeyValuePair.Create( entry.Key, translations[ entry.Key ] ) ) ] );

    private static ImmutableArray<KeyValuePair<string, string>> Read( string path ) =>
    [
        .. XDocument.Load( path, LoadOptions.PreserveWhitespace ).Root!.Elements( "data" )
            .Select( entry => KeyValuePair.Create( entry.Attribute( "name" )!.Value, entry.Element( "value" )?.Value ?? "" ) )
    ];
}
