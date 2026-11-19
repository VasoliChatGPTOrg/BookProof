using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace BookProof.Localization.Generator;

/// <summary>
/// Emits one string accessor per entry of each RESX catalog listed as an additional file with catalog metadata,
/// so a missing key fails compilation while the catalog stays the only source of the key list.
/// </summary>
[ Generator( LanguageNames.CSharp ) ]
public sealed class CatalogAccessorGenerator : IIncrementalGenerator
{
    private const string MetadataPrefix = "build_metadata.AdditionalFiles.";
    private static readonly Regex Identifier = new( "^[A-Z][A-Za-z0-9]*$" );
    private static readonly HashSet<string> ReservedNames = new( StringComparer.Ordinal ) { "Get", "Format", "Resources" };

    public void Initialize( IncrementalGeneratorInitializationContext context )
    {
        var catalogs = context.AdditionalTextsProvider
            .Combine( context.AnalyzerConfigOptionsProvider )
            .Select( ( pair, ct ) => Describe( pair.Left, pair.Right.GetOptions( pair.Left ), ct ) )
            .Where( catalog => catalog is not null );
        context.RegisterSourceOutput( catalogs, ( output, catalog ) => output.AddSource( catalog!.Name + ".g.cs", SourceText.From( catalog.Source, Encoding.UTF8 ) ) );
    }

    /// <summary>The accessor source for a catalog with <c>CatalogNamespace</c> and <c>CatalogAccess</c> metadata; other files yield null.</summary>
    private static Catalog? Describe( AdditionalText file, AnalyzerConfigOptions options, CancellationToken ct )
    {
        if ( !options.TryGetValue( MetadataPrefix + "CatalogNamespace", out var space ) || !options.TryGetValue( MetadataPrefix + "CatalogAccess", out var access ) )
            return null;
        if ( string.IsNullOrEmpty( space ) || access is not ( "internal" or "public" ) || file.GetText( ct ) is not { } text )
            return null;
        var name = Path.GetFileNameWithoutExtension( file.Path );
        var keys = XDocument.Parse( text.ToString() ).Root!.Elements( "data" ).Select( entry => ( string ) entry.Attribute( "name" )! ).ToList();
        var source = new StringBuilder()
            .Append( "// Generated from " ).Append( name ).Append( ".resx.\n" )
            .Append( "namespace " ).Append( space ).Append( ";\n\n" )
            .Append( access ).Append( " static partial class " ).Append( name ).Append( "\n{\n" );
        foreach ( var invalid in keys.Where( key => !Identifier.IsMatch( key ) || ReservedNames.Contains( key ) ).Concat( Duplicates( keys ) ) )
        {
            source.Append( "#error Resource name '" ).Append( invalid ).Append( "' must be a unique PascalCase identifier other than Get, Format or Resources.\n" );
        }

        foreach ( var key in keys.Distinct( StringComparer.Ordinal ).OrderBy( key => key, StringComparer.Ordinal ) )
        {
            source.Append( "    " ).Append( access ).Append( " static string " ).Append( key ).Append( " => Get();\n" );
        }

        return new Catalog( name, source.Append( "}\n" ).ToString() );
    }

    private static IEnumerable<string> Duplicates( List<string> keys ) => keys
        .GroupBy( key => key, StringComparer.Ordinal )
        .Where( group => group.Count() > 1 )
        .Select( group => group.Key );

    private sealed class Catalog( string name, string source )
    {
        public string Name { get; } = name;
        public string Source { get; } = source;
    }
}
