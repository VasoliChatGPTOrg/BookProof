using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace Vipl.BookProof.Generators.Localization;

/// <summary>
/// Emits one string accessor per entry of each RESX catalog listed as an additional file with catalog metadata,
/// so a missing key fails compilation while the catalog stays the only source of the key list. Catalog problems
/// become <c>#error</c> directives, and outputs are value tuples so unchanged catalogs stay cached.
/// </summary>
[ Generator( LanguageNames.CSharp ) ]
public sealed class CatalogAccessorGenerator : IIncrementalGenerator
{
    private const string MetadataPrefix = "build_metadata.AdditionalFiles.";
    private static readonly Regex Identifier = new( "^[A-Z][A-Za-z0-9]*$" );
    private static readonly HashSet<string> ReservedNames = [ with( StringComparer.Ordinal ), "Get", "Format", "Resources" ];

    public void Initialize( IncrementalGeneratorInitializationContext context )
    {
        var catalogs = context.AdditionalTextsProvider
            .Combine( context.AnalyzerConfigOptionsProvider )
            .Select( ( pair, ct ) => Describe( pair.Left, pair.Right.GetOptions( pair.Left ), ct ) )
            .Where( catalog => catalog is not null )
            .Select( ( catalog, _ ) => catalog!.Value );
        context.RegisterSourceOutput( catalogs, ( output, catalog ) => output.AddSource( catalog.Name + ".g.cs", SourceText.From( catalog.Source, Encoding.UTF8 ) ) );
    }

    /// <summary>The accessor source for a catalog with <c>CatalogNamespace</c> and <c>CatalogAccess</c> metadata; other files yield null.</summary>
    private static ( string Name, string Source )? Describe( AdditionalText file, AnalyzerConfigOptions options, CancellationToken ct )
    {
        if ( !options.TryGetValue( MetadataPrefix + "CatalogNamespace", out var space ) || !options.TryGetValue( MetadataPrefix + "CatalogAccess", out var access ) )
            return null;
        if ( string.IsNullOrEmpty( space ) || access is not ( "internal" or "public" ) || file.GetText( ct ) is not { } text )
            return null;
        var name = Path.GetFileNameWithoutExtension( file.Path );
        var source = new StringBuilder()
            .Append( "// Generated from " ).Append( name ).Append( ".resx.\n#nullable enable\n" )
            .Append( "namespace " ).Append( space ).Append( ";\n\n" )
            .Append( access ).Append( " static partial class " ).Append( name ).Append( "\n{\n" );
        if ( options.TryGetValue( MetadataPrefix + "CatalogResourceManager", out var generate ) && bool.TryParse( generate, out var enabled ) && enabled )
        {
            source.Append( access ).Append( " static global::System.Resources.ResourceManager Resources { get; } = new PackedTexts( typeof( " )
                .Append( name ).Append( " ) );\n" )
                .Append( """
                    private static string Get( [ global::System.Runtime.CompilerServices.CallerMemberName ] string key = "" ) =>
                        Resources.GetString( key, global::System.Globalization.CultureInfo.CurrentUICulture )
                            ?? throw new global::System.Resources.MissingManifestResourceException( key );

                """ );
        }

        source.Append( PackedTexts );

        XElement[] entries;
        try
        {
            entries = XDocument.Parse( text.ToString() ).Root?.Elements( "data" ).ToArray() ?? [];
        }
        catch ( XmlException error )
        {
            return ( name, source.Append( "#error " ).Append( name ).Append( ".resx is not valid XML: " ).Append( error.Message.Replace( '\n', ' ' ) ).Append( "\n}\n" ).ToString() );
        }

        var keys = entries.Select( entry => ( string? ) entry.Attribute( "name" ) ?? "" ).ToList();
        foreach ( var invalid in keys.Where( key => !Identifier.IsMatch( key ) || ReservedNames.Contains( key ) ).Concat( Duplicates( keys ) ) )
        {
            source.Append( "#error Resource name '" ).Append( invalid ).Append( "' must be a unique PascalCase identifier other than Get, Format or Resources.\n" );
        }

        foreach ( var entry in entries.Where( entry => entry.Attribute( "type" ) is not null ) )
        {
            source.Append( "#error Resource '" ).Append( ( string? ) entry.Attribute( "name" ) ).Append( "' is not a string; catalogs hold only text.\n" );
        }

        foreach ( var key in keys.Where( key => Identifier.IsMatch( key ) && !ReservedNames.Contains( key ) ).Distinct( StringComparer.Ordinal ).OrderBy( key => key, StringComparer.Ordinal ) )
        {
            source.Append( "    " ).Append( access ).Append( " static string " ).Append( key ).Append( " => Get();\n" );
        }

        return ( name, source.Append( "}\n" ).ToString() );
    }

    /// <summary>
    /// The resource manager of a catalog (#521). The host offers the texts of its language files as application data; a culture or
    /// an entry that they lack comes from the resources. Each catalog holds this type itself, because no module lies under all.
    /// </summary>
    private const string PackedTexts = """
            private sealed class PackedTexts : global::System.Resources.ResourceManager
            {
                private readonly string _catalog;

                public PackedTexts( string baseName, global::System.Reflection.Assembly assembly ) : base( baseName, assembly ) => _catalog = baseName[ ( baseName.LastIndexOf( '.' ) + 1 ) .. ];

                public PackedTexts( global::System.Type catalog ) : base( catalog ) => _catalog = catalog.Name;

                public override string? GetString( string name, global::System.Globalization.CultureInfo? culture )
                {
                    var texts = global::System.AppContext.GetData( "BookProof.InterfaceTexts" ) as global::System.Func<global::System.Globalization.CultureInfo, string, string, string?>;
                    return texts?.Invoke( culture ?? global::System.Globalization.CultureInfo.CurrentUICulture, _catalog, name ) ?? base.GetString( name, culture );
                }
            }

        """;

    private static IEnumerable<string> Duplicates( List<string> keys ) => keys
        .GroupBy( key => key, StringComparer.Ordinal )
        .Where( group => group.Count() > 1 )
        .Select( group => group.Key );
}
