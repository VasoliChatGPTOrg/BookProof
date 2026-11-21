using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace BookProof.Core;

/// <summary>One persistent author-CSS layer for selected content; it never writes named or imported stylesheets.</summary>
internal sealed class DirectStylesheet( string path, DirectStyleCatalog catalog )
{
    private const string Header = "/* BookProof direct formatting v1\n";
    private const string StylesheetStem = "Styles/bookproof-overrides";
    private const string ClassNamespacePrefix = "bp-d-";
    private const int NamespaceIdLength = 8;
    private static readonly byte[] HeaderBytes = Encoding.UTF8.GetBytes( Header );

    internal string Path { get; } = path;
    internal DirectStyleCatalog Catalog { get; private set; } = catalog;

    private readonly Dictionary<string, DirectStyle> _byClass = catalog.Styles.ToDictionary( style => style.ClassName, StringComparer.Ordinal );

    internal static DirectStylesheet Open( Book book, CancellationToken ct ) => Read( book, true, ct ) ?? new(
        BookAssets.AvailablePath( book, StylesheetStem, EpubFormat.CssExtension ), new( NewNamespace( book ), 1, [] ) );

    internal DirectStyle ForProperties( IReadOnlyDictionary<string, string> properties )
    {
        var normalized = DirectFormatting.ValidateProperties( properties );
        if ( Catalog.Styles.FirstOrDefault( style => style.Properties.SequenceEqual( normalized ) ) is { } existing )
            return existing;
        var created = new DirectStyle( Catalog.Namespace + Catalog.NextClassId.ToString( CultureInfo.InvariantCulture ), normalized );
        Catalog = Catalog with
        {
            NextClassId = checked( Catalog.NextClassId + 1 ),
            Styles = Catalog.Styles.Add( created )
        };
        _byClass.Add( created.ClassName, created );
        return created;
    }

    internal void Save( Book book )
    {
        var bytes = Encoding.UTF8.GetBytes( Serialize( Catalog ) );
        if ( !book.Resources.TryGetValue( Path, out var previous ) || !previous.AsSpan().SequenceEqual( bytes ) )
        {
            book.Resources[ Path ] = [ .. bytes ];
        }

        BookAssets.Register( book, Path, EpubFormat.Css, "bookproof-overrides" );
    }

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
        foreach ( var style in Catalog.Styles.OrderBy( style => style.ClassName, StringComparer.Ordinal ).Where( style => classes.Contains( style.ClassName, StringComparer.Ordinal ) ) )
        {
            foreach ( var ( property, value ) in style.Properties )
            {
                properties[ property ] = value;
            }
        }

        return properties;
    }

    internal DirectStylesheet Fork() => new( Path, Catalog );

    internal IReadOnlyList<string> WithoutProperties( IReadOnlyList<string> classes, IReadOnlySet<string> removed,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? legacy = null )
    {
        var result = new List<string>();
        foreach ( var token in classes )
        {
            IReadOnlyDictionary<string, string>? properties = _byClass.TryGetValue( token, out var owned ) ? owned.Properties : legacy?.GetValueOrDefault( token );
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
            var catalog = Read( book, false, default )?.Catalog;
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
            var catalog = Read( book, true, default )?.Catalog;
            if ( catalog is null )
                return [];
            var classes = catalog.Styles.Where( style => style.Properties.Keys.All( profile.AllowedCssProperties.Contains ) )
                .Select( style => style.ClassName ).ToImmutableHashSet( StringComparer.Ordinal );
            return classes.Count == 0 ? classes : classes.Add( catalog.ScopeClass );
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
                throw new InvalidDataException( ErrorText.Format( ErrorText.DirectStylesheetDamaged, path ) );
            }

            DirectStyleCatalog parsed;
            try
            {
                parsed = JsonSerializer.Deserialize<DirectStyleCatalog>( css[ Header.Length .. end ] ) ?? throw new JsonException();
            }
            catch ( JsonException error )
            {
                throw new InvalidDataException( ErrorText.Format( ErrorText.DirectStylesheetDamaged, path ), error );
            }

            var normalized = Normalize( parsed, path );
            if ( requireUnchanged && css != Serialize( normalized ) )
            {
                throw new InvalidDataException( ErrorText.Format( ErrorText.DirectStylesheetChanged, path ) );
            }

            return new( path, normalized );
        }

        return null;
    }

    private static DirectStyleCatalog Normalize( DirectStyleCatalog value, string path )
    {
        if ( value.Namespace is not { } classNamespace || !Regex.IsMatch( classNamespace, "^bp-d-[0-9a-f]{8}-$", RegexOptions.CultureInvariant ) || value.NextClassId < 1 || value.Styles.IsDefault ||
            value.Styles.Any( style => style is null || string.IsNullOrEmpty( style.ClassName ) || style.Properties is null ) )
        {
            throw new InvalidDataException( ErrorText.Format( ErrorText.DirectStylesheetDamaged, path ) );
        }

        var styles = value.Styles.Select( style => style with
        {
            Properties = DirectFormatting.ValidateProperties( style.Properties )
        } ).OrderBy( style => style.ClassName, StringComparer.Ordinal ).ToImmutableArray();
        if ( styles.Select( style => style.ClassName ).Distinct( StringComparer.Ordinal ).Count() != styles.Length || styles.Any( style =>
            !style.ClassName.StartsWith( classNamespace, StringComparison.Ordinal ) || style.Properties.Count == 0 ||
            !int.TryParse( style.ClassName[ classNamespace.Length .. ], NumberStyles.None, CultureInfo.InvariantCulture, out var id ) || id < 1 || id >= value.NextClassId ) )
        {
            throw new InvalidDataException( ErrorText.Format( ErrorText.DirectStylesheetDamaged, path ) );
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
        var metadata = JsonSerializer.Serialize( ordered ).Replace( "/", "\\u002F" );
        return Header + metadata + "\n*/\n\n" + string.Join( "\n\n", ordered.Styles.Select( style => style.Css ) ) + "\n";
    }

    private static string NewNamespace( Book book )
    {
        var sources = book.AllDocuments
            .Select( document => document.Serialize() )
            .Concat( book.StylesheetPaths.Select( path => Book.Decode( book.Resources[ path ] ) ) )
            .ToArray();
        string prefix;
        do
        {
            prefix = ClassNamespacePrefix + Guid.NewGuid().ToString( "N" )[ .. NamespaceIdLength ] + "-";
        } while ( sources.Any( source => source.Contains( prefix.TrimEnd( '-' ), StringComparison.Ordinal ) ) );

        return prefix;
    }
}
