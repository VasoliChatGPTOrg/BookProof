using System.Collections.Frozen;
using System.Globalization;
using System.Text.Json;

namespace Vipl.BookProof.PrintModel;

/// <summary>
/// The bundled paper formats: the embedded, versioned <c>PaperFormats.json</c>, each row with the standard that defines
/// it and each group with its source, reference and license (#415). A profile names a format by its identifier, which
/// never changes, or states its own dimensions as a custom format. The catalog holds physical sizes only; device screens
/// are a separate catalog and never stand in for paper.
/// </summary>
public static class PaperCatalog
{
    private const string TableResource = "BookProof.PaperFormats.json";

    private const string CustomPrefix = "custom:";

    private const char CustomSeparator = 'x';

    /// <summary>The shortest edge a custom format may have: one centimeter.</summary>
    public const long MinimumEdgeMicrometers = 10_000;

    /// <summary>The longest edge a custom format may have: five meters, beyond any sheet a press or plotter takes.</summary>
    public const long MaximumEdgeMicrometers = 5_000_000;

    /// <summary>The most formats a compact paper menu lists before it leads to the whole catalog (#415).</summary>
    public const int ShortListLimit = 12;

    private sealed record Table( int SchemaVersion, ImmutableArray<PaperFormatGroup> FormatGroups, ImmutableArray<PaperFormat> Formats, ImmutableArray<string> CommonIds );

    private static readonly Table Loaded = Load();

    /// <summary>The version of the bundled table; it grows when a format is added or corrected.</summary>
    public static int Version => Loaded.SchemaVersion;

    /// <summary>The groups of the table in table order, each with the source its dimensions come from.</summary>
    public static ImmutableArray<PaperFormatGroup> Groups => Loaded.FormatGroups;

    public static ImmutableArray<PaperFormat> All { get; } = Loaded.Formats;

    /// <summary>The few formats a compact paper menu offers besides a person's favorites and recent sizes, in catalog order.</summary>
    public static ImmutableArray<PaperFormat> Common { get; } = [ .. Loaded.Formats.Where( format => Loaded.CommonIds.Contains( format.Id ) ) ];

    private static readonly FrozenDictionary<string, PaperFormat> ByName = All
        .SelectMany( format => format.Aliases.Prepend( format.Name ).Prepend( format.Id ).Select( name => ( name, format ) ) )
        .DistinctBy( named => named.name, StringComparer.OrdinalIgnoreCase )
        .ToFrozenDictionary( named => named.name, named => named.format, StringComparer.OrdinalIgnoreCase );

    /// <summary>The catalog format with that identifier, name or alias, in any letter case.</summary>
    public static PaperFormat? Find( string name ) => ByName.GetValueOrDefault( name.Trim() );

    /// <summary>The format a profile value names: a catalog format by its identifier, or custom dimensions within the limits.</summary>
    public static PaperFormat? Resolve( string value )
    {
        if ( !value.StartsWith( CustomPrefix, StringComparison.Ordinal ) )
            return All.FirstOrDefault( format => format.Id == value );
        var edges = value[ CustomPrefix.Length .. ].Split( CustomSeparator );
        return edges.Length == 2 && Edge( edges[ 0 ] ) is { } width && Edge( edges[ 1 ] ) is { } height && IsCustomSize( width, height ) ? Custom( width, height ) : null;
    }

    public static bool IsCustomSize( long widthMicrometers, long heightMicrometers ) =>
        Math.Min( widthMicrometers, heightMicrometers ) >= MinimumEdgeMicrometers && Math.Max( widthMicrometers, heightMicrometers ) <= MaximumEdgeMicrometers;

    /// <summary>
    /// A format with its own dimensions, stored portrait like the catalog's. Dimensions a catalog format already has
    /// give that format, so the same size is never listed under two names.
    /// </summary>
    public static PaperFormat Custom( long widthMicrometers, long heightMicrometers )
    {
        if ( !IsCustomSize( widthMicrometers, heightMicrometers ) )
        {
            throw new InvalidDataException( ErrorText.Format( PrintModelText.ThePaperSizeIsOutsideTheLimits, MinimumEdgeMicrometers / 1_000, MaximumEdgeMicrometers / 1_000 ) );
        }
        var ( width, height ) = ( Math.Min( widthMicrometers, heightMicrometers ), Math.Max( widthMicrometers, heightMicrometers ) );
        return All.FirstOrDefault( format => format.WidthMicrometers == width && format.HeightMicrometers == height && !format.Historical )
            ?? new( string.Create( CultureInfo.InvariantCulture, $"{CustomPrefix}{width}{CustomSeparator}{height}" ),
                "",
                PaperFamily.Custom,
                width,
                height,
                "",
                [],
                PaperStatus.Custom );
    }

    /// <summary>
    /// The catalog formats that match every word of the query in their name, aliases, standard, family or dimensions in
    /// millimeters or inches, in catalog order. An empty query lists everything.
    /// </summary>
    /// <param name="query">The words to find, in any letter case.</param>
    /// <param name="caption">What a list says about a format in the person's language, so that its words are found as well (#415: "localization").</param>
    public static ImmutableArray<PaperFormat> Search( string query, Func<PaperFormat, string>? caption = null )
    {
        var words = Normalized( query ).Split( ' ', StringSplitOptions.RemoveEmptyEntries );
        return [ .. All.Where( IsFound ) ];

        bool IsFound( PaperFormat format )
        {
            var text = caption is null ? Searchable[ format.Id ] : Searchable[ format.Id ] + " " + Normalized( caption( format ) );
            return words.All( word => text.Contains( word, StringComparison.Ordinal ) );
        }
    }

    /// <summary>The text each catalog format is found by, keyed by its identifier.</summary>
    private static readonly FrozenDictionary<string, string> Searchable = All.ToFrozenDictionary( format => format.Id, SearchText, StringComparer.Ordinal );

    private static string SearchText( PaperFormat format )
    {
        return Normalized( string.Join( ' ',
            format.Aliases.Prepend( format.CurrentStandard ).Prepend( format.Standard ).Prepend( format.Status.ToString() ).Prepend( format.Family.ToString() ).Prepend( format.Name )
            .Prepend( format.Id )
            .Append( Size( format, PaperUnit.Millimeter ) )
            .Append( Size( format, PaperUnit.Inch ) ) ) );

        static string Size( PaperFormat format, PaperUnit unit ) => string.Create( CultureInfo.InvariantCulture,
            $"{PaperUnits.FromMicrometers( format.WidthMicrometers, unit ):0.##} x {PaperUnits.FromMicrometers( format.HeightMicrometers, unit ):0.##} {PaperUnits.Symbol( unit )}" );
    }

    /// <summary>Lower case with one spelling of the multiplication sign and a decimal point, so that "148×210" and "8,5" are found.</summary>
    private static string Normalized( string text ) => text.ToLowerInvariant().Replace( "×", " x ", StringComparison.Ordinal ).Replace( ',', '.' );

    private static long? Edge( string text ) => long.TryParse( text, NumberStyles.None, CultureInfo.InvariantCulture, out var edge ) ? edge : null;

    /// <summary>The group a catalog format is listed under, with its source.</summary>
    public static PaperFormatGroup Group( PaperFormat format ) => Groups.First( group => group.Family == format.Family );

    /// <summary>
    /// The formats a compact paper menu offers (#415): the favorites, then the sizes used recently, then the common formats,
    /// each once and at most <see cref="ShortListLimit"/>. A recent custom size is offered; a value nothing resolves is left
    /// out. The whole catalog stays reachable from the full picker.
    /// </summary>
    public static ImmutableArray<PaperFormat> ShortList( IEnumerable<string> favorites, IEnumerable<string> recent ) =>
    [
        .. favorites.Concat( recent )
            .Select( Resolve )
            .OfType<PaperFormat>()
            .Concat( Common )
            .DistinctBy( format => format.Id )
            .Take( ShortListLimit )
    ];

    private static Table Load() => EmbeddedTable.Read( TableResource,
        root =>
    {
        ImmutableArray<PaperFormatGroup> groups = [ .. root.GetProperty( "groups" ).EnumerateArray().Select( ReadGroup ) ];
        var formats = root.GetProperty( "formats" ).EnumerateArray().ToArray();
        return new Table( root.GetProperty( "version" ).GetInt32(),
            groups,
            [ .. formats.Select( row => Format( row, groups ) ) ],
            [ .. formats.Where( row => row.TryGetProperty( "common", out var common ) && common.GetBoolean() ).Select( row => row.GetProperty( "id" ).GetString()! ) ] );
    } );

    private static PaperFormatGroup ReadGroup( JsonElement row ) => new( Enum.Parse<PaperFamily>( row.GetProperty( "family" ).GetString()! ),
        Enum.Parse<PaperUse>( row.GetProperty( "use" ).GetString()!, true ),
        row.GetProperty( "source" ).GetString()!,
        row.GetProperty( "reference" ).GetString()!,
        row.GetProperty( "license" ).GetString()! );

    /// <summary>A row of the table; its group gives its use, and a family without a group is a defect of the table.</summary>
    private static PaperFormat Format( JsonElement row, ImmutableArray<PaperFormatGroup> groups )
    {
        var family = Enum.Parse<PaperFamily>( row.GetProperty( "family" ).GetString()! );
        var group = groups.FirstOrDefault( candidate => candidate.Family == family )
            ?? throw new InvalidDataException( "The paper table lists no group for " + family );
        return new( row.GetProperty( "id" ).GetString()!,
            row.GetProperty( "name" ).GetString()!,
            family,
            row.GetProperty( "width" ).GetInt64(),
            row.GetProperty( "height" ).GetInt64(),
            row.GetProperty( "standard" ).GetString()!,
            row.TryGetProperty( "aliases", out var aliases ) ? [ .. aliases.EnumerateArray().Select( alias => alias.GetString()! ) ] : [],
            row.TryGetProperty( "status", out var status ) ? Enum.Parse<PaperStatus>( status.GetString()!, true ) : PaperStatus.Standard,
            group.Use,
            row.TryGetProperty( "current", out var current ) ? current.GetString()! : "" );
    }
}
