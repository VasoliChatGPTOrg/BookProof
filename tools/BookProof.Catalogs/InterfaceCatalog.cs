using System.Collections.Immutable;
using System.Xml.Linq;
using Vipl.BookProof.Preferences;

namespace Vipl.BookProof.Catalogs;

/// <summary>One neutral catalog of the sources, with the path that its satellites share: <c>UiText</c> for <c>UiText.resx</c>.</summary>
public sealed record InterfaceCatalog( string Name, string Stem )
{
    private const string Extension = ".resx";

    /// <summary>Build output folders, whose copies of a catalog are not sources.</summary>
    internal static readonly string[] BuildOutputFolders = [ "bin", "obj" ];

    /// <summary>Every neutral catalog under a source directory, in the order of their names.</summary>
    public static ImmutableArray<InterfaceCatalog> All( string sourceDirectory ) =>
    [
        .. Directory.EnumerateFiles( sourceDirectory, "*" + Extension, SearchOption.AllDirectories )
            .Where( path => !Path.GetRelativePath( sourceDirectory, path ).Split( Path.DirectorySeparatorChar ).Intersect( BuildOutputFolders ).Any() )
            .Select( path => new InterfaceCatalog( Path.GetFileNameWithoutExtension( path ), path[ .. ^ Extension.Length ] ) )
            .Where( catalog => !catalog.Name.Contains( '.' ) )
            .OrderBy( catalog => catalog.Name, StringComparer.Ordinal )
    ];

    /// <summary>The entries in the order of the file.</summary>
    public ImmutableArray<KeyValuePair<string, string>> English() => Read( Stem + Extension );

    /// <summary>The entries of a language; empty when the catalog has none.</summary>
    public ImmutableArray<KeyValuePair<string, string>> Entries( InterfaceLocale locale ) => File.Exists( Satellite( locale ) ) ? Read( Satellite( locale ) ) : [];

    public string Satellite( InterfaceLocale locale ) => locale == InterfaceLocales.English ? Stem + Extension : $"{Stem}.{locale.Catalog}{Extension}";

    /// <summary>Writes the satellite of a language in the order of the English entries; one without a translation is left out.</summary>
    public void Write( InterfaceLocale locale, IReadOnlyDictionary<string, string> translations )
    {
        var root = XDocument.Load( Stem + Extension ).Root!;
        var satellite = new XElement( "root", root.Elements( "resheader" ).Select( header => new XElement( header ) ) );
        foreach ( var ( key, _ ) in English().Where( entry => translations.ContainsKey( entry.Key ) ) )
        {
            satellite.Add( new XElement( "data", new XAttribute( "name", key ), new XAttribute( XNamespace.Xml + "space", "preserve" ), new XElement( "value", translations[ key ] ) ) );
        }
        File.WriteAllText( Satellite( locale ), new XDeclaration( "1.0", "utf-8", null ) + "\n" + satellite.ToString().ReplaceLineEndings( "\n" ) + "\n" );
    }

    private static ImmutableArray<KeyValuePair<string, string>> Read( string path ) =>
    [
        .. XDocument.Load( path, LoadOptions.PreserveWhitespace ).Root!.Elements( "data" )
            .Select( entry => KeyValuePair.Create( entry.Attribute( "name" )!.Value, entry.Element( "value" )?.Value ?? "" ) )
    ];
}
