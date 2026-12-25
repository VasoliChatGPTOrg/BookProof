using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Vipl.BookProof.StyleEngine.Localization;

namespace Vipl.BookProof.StyleEngine;

/// <summary>One persistent author-CSS layer for selected content; it never writes named or imported stylesheets.</summary>
internal sealed partial class DirectStylesheet( string path, DirectStyleCatalog catalog )
{
    private const string Header = "/* BookProof direct formatting v1\n";
    private const string StylesheetStem = "Styles/bookproof-overrides";
    private const string ClassNamespacePrefix = "bp-d-";

    /// <summary>Whether a class is one this stylesheet generates for direct formatting.</summary>
    internal static bool OwnsClass( string className ) => className.StartsWith( ClassNamespacePrefix, StringComparison.Ordinal );

    private const int NamespaceIdLength = 8;
    private static readonly byte[] HeaderBytes = Encoding.UTF8.GetBytes( Header );

    internal string Path { get; } = path;
    internal DirectStyleCatalog Catalog { get; private set; } = catalog;

    private readonly Dictionary<string, DirectStyle> _byClass = catalog.Styles.ToDictionary( style => style.ClassName, StringComparer.Ordinal );
    private readonly Dictionary<string, DirectStyle> _byProperties = catalog.Styles
        .GroupBy( style => CssRules.PropertyIdentity( style.Properties ), StringComparer.Ordinal )
        .ToDictionary( group => group.Key, group => group.OrderBy( style => style.ClassName, StringComparer.Ordinal ).First(), StringComparer.Ordinal );

    internal static DirectStylesheet? Existing( Book book, CancellationToken ct ) => Read( book, true, ct );

    internal static DirectStylesheet Open( Book book, CancellationToken ct ) => Existing( book, ct ) ?? new(
        BookAssets.AvailablePath( book, StylesheetStem, EpubFormat.CssExtension ), new( NewNamespace( book ), 1, [] ) );

    internal DirectStyle ForProperties( IReadOnlyDictionary<string, string> properties )
    {
        var normalized = DirectFormatting.ValidateProperties( properties );
        var identity = CssRules.PropertyIdentity( normalized );
        if ( _byProperties.TryGetValue( identity, out var existing ) )
            return existing;
        var created = new DirectStyle( Catalog.Namespace + Catalog.NextClassId.ToString( CultureInfo.InvariantCulture ), normalized );
        Catalog = Catalog with
        {
            NextClassId = checked( Catalog.NextClassId + 1 ),
            Styles = Catalog.Styles.Add( created )
        };
        _byClass.Add( created.ClassName, created );
        _byProperties.Add( identity, created );
        return created;
    }

    internal void Save( Book book )
    {
        var bytes = Bytes();
        if ( !book.Resources.TryGetValue( Path, out var previous ) || !previous.AsSpan().SequenceEqual( bytes.AsSpan() ) )
        {
            book.Resources[ Path ] = bytes;
        }

        BookAssets.Register( book, Path, EpubFormat.Css, "bookproof-overrides" );
    }

    internal ImmutableArray<byte> Bytes() => [ .. Encoding.UTF8.GetBytes( Serialize( Catalog ) ) ];

    internal bool IsOwnedClass( string token ) => _byClass.ContainsKey( token );

    internal DirectStyle? Find( IReadOnlyDictionary<string, string> properties )
        => _byProperties.GetValueOrDefault( CssRules.PropertyIdentity( properties ) );

    internal IReadOnlyList<string> RewriteClasses( IReadOnlyList<string> classes, DirectStyle requested,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> legacy )
    {
        var result = WithoutProperties( classes, requested.Properties.Keys.ToImmutableHashSet( StringComparer.Ordinal ), legacy ).ToList();
        if ( !result.Contains( Catalog.ScopeClass, StringComparer.Ordinal ) )
        {
            result.Add( Catalog.ScopeClass );
        }
        if ( !result.Contains( requested.ClassName, StringComparer.Ordinal ) )
        {
            result.Add( requested.ClassName );
        }

        return result;
    }

    internal IReadOnlyDictionary<string, string> PropertiesFor( IReadOnlyList<string> classes )
    {
        var properties = new Dictionary<string, string>( StringComparer.Ordinal );
        if ( !classes.Contains( Catalog.ScopeClass, StringComparer.Ordinal ) )
            return properties;
        foreach ( var style in classes.Select( token => _byClass.GetValueOrDefault( token ) ).OfType<DirectStyle>()
            .OrderBy( style => style.ClassName, StringComparer.Ordinal ) )
        {
            foreach ( var ( property, value ) in style.Properties )
            {
                properties[ property ] = value;
            }
        }

        return properties;
    }

    internal DirectStylesheet Fork() => new( Path, Catalog );

    internal void RemoveUnused( Book book, CancellationToken ct )
    {
        if ( Catalog.Styles.IsEmpty )
            return;
        RemoveUnused( book.ReadClassUsage( ct ) );
    }

    internal int RemoveUnused( ClassUsage references )
    {
        if ( !references.UncertainResources.IsEmpty )
            return 0;
        var removed = Catalog.Styles.Where( style => !references.Counts.ContainsKey( style.ClassName ) ).ToArray();
        if ( removed.Length == 0 )
            return 0;
        var names = removed.Select( style => style.ClassName ).ToHashSet( StringComparer.Ordinal );
        Catalog = Catalog with
        {
            Styles = [ .. Catalog.Styles.Where( style => !names.Contains( style.ClassName ) ) ]
        };
        foreach ( var name in names )
        {
            _byClass.Remove( name );
        }
        _byProperties.Clear();
        foreach ( var remaining in Catalog.Styles.OrderBy( style => style.ClassName, StringComparer.Ordinal ) )
        {
            _byProperties.TryAdd( CssRules.PropertyIdentity( remaining.Properties ), remaining );
        }
        return removed.Length;
    }

    internal IReadOnlyList<string> WithoutProperties( IReadOnlyList<string> classes, IReadOnlySet<string> removed,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? legacy = null )
    {
        var result = new List<string>();
        foreach ( var token in classes )
        {
            var properties = _byClass.TryGetValue( token, out var owned ) ? owned.Properties : legacy?.GetValueOrDefault( token );
            if ( properties is null || !properties.Keys.Any( removed.Contains ) )
            {
                result.Add( token );
                continue;
            }

            var remaining = properties.Where( pair => !removed.Contains( pair.Key ) ).ToDictionary( StringComparer.Ordinal );
            if ( remaining.Count > 0 )
            {
                result.Add( ForProperties( remaining ).ClassName );
            }
        }

        if ( !result.Any( _byClass.ContainsKey ) )
        {
            result.RemoveAll( token => token == Catalog.ScopeClass );
        }
        return result;
    }

    internal static ImmutableHashSet<string> ClassNames( Book book )
    {
        try
        {
            var catalog = Read( book, false, CancellationToken.None )?.Catalog;
            return catalog is null ? [] : catalog.Styles.Select( style => style.ClassName ).Append( catalog.ScopeClass ).ToImmutableHashSet( StringComparer.Ordinal );
        }
        catch ( InvalidDataException )
        {
            // An edited metadata comment never prevents reading the author's raw CSS.
            return [];
        }
    }

    internal static ImmutableHashSet<string> ApprovedGeneratedClasses( Book book, ValidationProfile profile )
    {
        try
        {
            var catalog = Read( book, true, CancellationToken.None )?.Catalog;
            if ( catalog is null )
                return [];
            var classes = catalog.Styles.Where( style => style.Properties.Keys.All( profile.AllowedCssProperties.Contains ) )
                .Select( style => style.ClassName ).ToImmutableHashSet( StringComparer.Ordinal );
            return classes.Add( catalog.ScopeClass );
        }
        catch ( InvalidDataException )
        {
            return [];
        }
    }

    private static DirectStylesheet? Read( Book book, bool requireUnchanged, CancellationToken ct )
    {
        foreach ( var path in book.StylesheetPaths )
        {
            ct.ThrowIfCancellationRequested();
            var bytes = book.Resources[ path ];
            if ( !bytes.AsSpan().StartsWith( HeaderBytes ) )
                continue;
            var css = Book.Decode( bytes );
            var end = css.IndexOf( "\n*/", Header.Length, StringComparison.Ordinal );
            if ( end < 0 )
            {
                throw new InvalidDataException( ErrorText.Format( StyleEngineErrors.DirectStylesheetDamaged, path ) );
            }

            DirectStyleCatalog parsed;
            try
            {
                parsed = JsonSerializer.Deserialize( css[ Header.Length .. end ], SavedCatalogJson.Default.DirectStyleCatalog ) ?? throw new JsonException();
            }
            catch ( JsonException error )
            {
                throw new InvalidDataException( ErrorText.Format( StyleEngineErrors.DirectStylesheetDamaged, path ), error );
            }

            var normalized = Normalize( parsed, path );
            if ( requireUnchanged && css != Serialize( normalized ) )
            {
                throw new InvalidDataException( ErrorText.Format( StyleEngineErrors.DirectStylesheetChanged, path ) );
            }

            return new( path, normalized );
        }

        return null;
    }

    [ GeneratedRegex( "^bp-d-[0-9a-f]{8}-$", RegexOptions.CultureInvariant ) ]
    private static partial Regex ClassNamespace();

    private static DirectStyleCatalog Normalize( DirectStyleCatalog value, string path )
    {
        if ( value.Namespace is not { } classNamespace || !ClassNamespace().IsMatch( classNamespace ) || value.NextClassId < 1 || value.Styles.IsDefault ||
            SavedEntries.HasNullEntry( value.Styles ) || value.Styles.Any( style => string.IsNullOrEmpty( style.ClassName ) ) )
        {
            throw new InvalidDataException( ErrorText.Format( StyleEngineErrors.DirectStylesheetDamaged, path ) );
        }

        var styles = value.Styles.Select( style => style with
        {
            Properties = DirectFormatting.ValidateProperties( style.Properties )
        } ).OrderBy( style => style.ClassName, StringComparer.Ordinal ).ToImmutableArray();
        if ( styles.Select( style => style.ClassName ).Distinct( StringComparer.Ordinal ).Count() != styles.Length || styles.Any( style =>
            !style.ClassName.StartsWith( classNamespace, StringComparison.Ordinal ) || style.Properties.Count == 0 ||
            !int.TryParse( style.ClassName[ classNamespace.Length .. ], NumberStyles.None, CultureInfo.InvariantCulture, out var id ) || id < 1 || id >= value.NextClassId ) )
        {
            throw new InvalidDataException( ErrorText.Format( StyleEngineErrors.DirectStylesheetDamaged, path ) );
        }

        return value with
        {
            Styles = styles
        };
    }

    private static string Serialize( DirectStyleCatalog value )
    {
        var ordered = value with
        {
            Styles = [ .. value.Styles.OrderBy( style => style.ClassName, StringComparer.Ordinal ) ]
        };
        var metadata = JsonSerializer.Serialize( ordered, CatalogJson.Default.DirectStyleCatalog ).Replace( "/", "\\u002F" );
        return Header + metadata + "\n*/\n\n" + string.Join( "\n\n", ordered.Styles.Select( style => style.Css ) ) + "\n";
    }

    private static string NewNamespace( Book book )
    {
        var sources = book.AllDocuments
            .Select( document => document.Serialize() )
            .Concat( book.StylesheetPaths.Select( path => Book.DecodeStylesheet( book.Resources[ path ] ) ) )
            .ToArray();
        string prefix;
        do
        {
            prefix = ClassNamespacePrefix + Guid.NewGuid().ToString( "N" )[ .. NamespaceIdLength ] + "-";
        } while ( sources.Any( source => source.Contains( prefix.TrimEnd( '-' ), StringComparison.Ordinal ) ) );

        return prefix;
    }

    [ JsonSerializable( typeof( DirectStyleCatalog ) ) ]
    private sealed partial class CatalogJson : JsonSerializerContext;

    /// <summary>Reads saved data under the <see cref="SavedEntries"/> policy: annotations and required parameters hold.</summary>
    [ JsonSourceGenerationOptions( RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true ) ]
    [ JsonSerializable( typeof( DirectStyleCatalog ) ) ]
    private sealed partial class SavedCatalogJson : JsonSerializerContext;
}
