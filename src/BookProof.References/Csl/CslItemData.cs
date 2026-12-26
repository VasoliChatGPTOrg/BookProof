using System.Collections.Frozen;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Vipl.BookProof.References;

/// <summary>A personal or institutional name as CSL JSON describes it; a literal name renders as written.</summary>
public sealed record CslName
{
    public string? Family { get; init; }
    public string? Given { get; init; }
    public string? Literal { get; init; }
    public string? DroppingParticle { get; init; }
    public string? NonDroppingParticle { get; init; }
    public string? Suffix { get; init; }
    public bool CommaSuffix { get; init; }

    internal bool IsEmpty => string.IsNullOrWhiteSpace( Literal ) && string.IsNullOrWhiteSpace( Family ) && string.IsNullOrWhiteSpace( Given );
}

/// <summary>A calendar date; month and day are 0 when unknown. Months 13 to 16 are the seasons, as CSL JSON encodes them.</summary>
public readonly record struct CslDatePoint( int Year, int Month = 0, int Day = 0 );

/// <summary>A date or date range of an item, or the literal text of a date that has no parts.</summary>
public sealed record CslDate( ImmutableArray<CslDatePoint> Points, string? Literal = null, bool Circa = false )
{
    internal bool IsEmpty => Points.IsDefaultOrEmpty && string.IsNullOrWhiteSpace( Literal );

    public bool Equals( CslDate? other ) => other is not null && Literal == other.Literal && Circa == other.Circa && ContentEquality.Same( Points, other.Points );

    public override int GetHashCode() => HashCode.Combine( Literal, Circa, ContentEquality.Hash( Points ) );
}

/// <summary>
/// One bibliographic item in the CSL data model: its type, its ordinary and number variables as text, its name variables and its
/// date variables. Rich text inside a variable is kept as written; rendering escapes it except the CSL JSON formatting tags.
/// </summary>
public sealed partial record CslItemData( string Id, string Type, ImmutableDictionary<string, string> Variables,
    ImmutableDictionary<string, ImmutableArray<CslName>> Names, ImmutableDictionary<string, CslDate> Dates )
{
    private const string DefaultType = "document";

    /// <summary>
    /// BibTeX and RIS record types that the project's import keeps as written, with the CSL type they correspond to. BibTeX
    /// entry types ignore case.
    /// </summary>
    private static readonly FrozenDictionary<string, string> ImportedTypes = new Dictionary<string, string>
    {
        [ "article" ] = "article-journal",
        [ "inproceedings" ] = "paper-conference",
        [ "conference" ] = "paper-conference",
        [ "incollection" ] = "chapter",
        [ "inbook" ] = "chapter",
        [ "phdthesis" ] = "thesis",
        [ "mastersthesis" ] = "thesis",
        [ "techreport" ] = "report",
        [ "misc" ] = "document",
        [ "online" ] = "webpage",
        [ "JOUR" ] = "article-journal",
        [ "BOOK" ] = "book",
        [ "CHAP" ] = "chapter",
        [ "CONF" ] = "paper-conference",
        [ "CPAPER" ] = "paper-conference",
        [ "THES" ] = "thesis",
        [ "RPRT" ] = "report",
        [ "ELEC" ] = "webpage",
        [ "GEN" ] = "document"
    }.ToFrozenDictionary( StringComparer.OrdinalIgnoreCase );

    [ GeneratedRegex( @"^(-?\d{1,4})(?:-(\d{1,2})(?:-(\d{1,2}))?)?$", RegexOptions.CultureInvariant ) ]
    private static partial Regex IsoDate();

    [ GeneratedRegex( @"^(\d{4})/(\d{1,2})?/(\d{1,2})?/?$", RegexOptions.CultureInvariant ) ]
    private static partial Regex RisDate();

    internal string? Variable( string name ) => Variables.GetValueOrDefault( name );

    internal string? Language => Variable( "language" );

    public bool Equals( CslItemData? other ) => other is not null && Id == other.Id && Type == other.Type &&
        Same( Variables, other.Variables, string.Equals ) && Same( Dates, other.Dates, Equals ) &&
        Same( Names, other.Names, ContentEquality.Same );

    public override int GetHashCode() => HashCode.Combine( Id, Type, Variables.Count, Names.Count, Dates.Count );

    private static bool Same<T>( ImmutableDictionary<string, T> left, ImmutableDictionary<string, T> right, Func<T, T, bool> equal ) =>
        left.Count == right.Count && left.All( entry => right.TryGetValue( entry.Key, out var value ) && equal( entry.Value, value ) );

    /// <summary>Reads a CSL JSON array of items within <see cref="CslLimits"/>; an item without an ID or a repeated ID refuses the data.</summary>
    public static ImmutableArray<CslItemData> ParseJson( ReadOnlyMemory<byte> utf8, CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        if ( utf8.Length > CslLimits.MaximumItemDataBytes )
        {
            throw new InvalidDataException( ReferenceUiText.Format( ReferenceUiText.CslItemsTooLarge, CslLimits.MaximumItemDataBytes ) );
        }
        try
        {
            using var document = JsonDocument.Parse( utf8, new JsonDocumentOptions
            {
                AllowDuplicateProperties = false,
                MaxDepth = CslLimits.MaximumItemDataDepth
            } );
            if ( document.RootElement.ValueKind != JsonValueKind.Array )
            {
                throw new InvalidDataException( ReferenceUiText.CslItemsMalformed );
            }
            if ( document.RootElement.GetArrayLength() > CslLimits.MaximumItems )
            {
                throw new InvalidDataException( ReferenceUiText.Format( ReferenceUiText.CslTooManyItems, CslLimits.MaximumItems ) );
            }
            var items = ImmutableArray.CreateBuilder<CslItemData>();
            var ids = new HashSet<string>( StringComparer.Ordinal );
            foreach ( var element in document.RootElement.EnumerateArray() )
            {
                ct.ThrowIfCancellationRequested();
                var item = ReadItem( element );
                if ( !ids.Add( item.Id ) )
                {
                    throw new InvalidDataException( ReferenceUiText.Format( ReferenceUiText.CslDuplicateItem, item.Id ) );
                }
                items.Add( item );
            }
            return items.ToImmutable();
        }
        catch ( JsonException error )
        {
            throw new InvalidDataException( ReferenceUiText.CslItemsMalformed, error );
        }
    }

    private static CslItemData ReadItem( JsonElement item )
    {
        if ( item.ValueKind != JsonValueKind.Object || JsonFields.Text( item, "id", allowNumber: true ) is not { Length: > 0 } id )
        {
            throw new InvalidDataException( ReferenceUiText.CslItemsMalformed );
        }
        var variables = ImmutableDictionary.CreateBuilder<string, string>( StringComparer.Ordinal );
        var names = ImmutableDictionary.CreateBuilder<string, ImmutableArray<CslName>>( StringComparer.Ordinal );
        var dates = ImmutableDictionary.CreateBuilder<string, CslDate>( StringComparer.Ordinal );
        foreach ( var property in item.EnumerateObject().Where( property => property.Name is not ( "id" or "type" ) ) )
        {
            switch ( property.Value.ValueKind )
            {
                case JsonValueKind.String when property.Value.GetString()?.Trim() is { Length: > 0 } text:
                    variables[ property.Name ] = text;
                    break;
                case JsonValueKind.Number:
                    variables[ property.Name ] = property.Value.GetRawText();
                    break;
                case JsonValueKind.Array when property.Value.EnumerateArray().All( value => value.ValueKind == JsonValueKind.Object ):
                    names[ property.Name ] = [ .. property.Value.EnumerateArray().Select( ReadName ).Where( name => !name.IsEmpty ) ];
                    break;
                case JsonValueKind.Object when ReadDate( property.Value ) is { IsEmpty: false } date:
                    dates[ property.Name ] = date;
                    break;
                case JsonValueKind.Undefined:
                case JsonValueKind.True:
                case JsonValueKind.False:
                case JsonValueKind.Null:
                default:
                    break;
            }
        }
        var type = JsonFields.Text( item, "type" ) is { Length: > 0 } declared ? declared : DefaultType;
        return new( id, type, variables.ToImmutable(), names.ToImmutable(), dates.ToImmutable() );
    }

    private static CslName ReadName( JsonElement name )
    {
        var family = JsonFields.Text( name, "family" );
        var particle = JsonFields.Text( name, "non-dropping-particle" );
        var parse = JsonFields.Property( name, "parse-names" ).ValueKind != JsonValueKind.False;
        if ( parse && particle is null && family is not null )
        {
            ( particle, family ) = SplitParticle( family );
        }
        return new()
        {
            Family = family,
            Given = JsonFields.Text( name, "given" ),
            Literal = JsonFields.Text( name, "literal" ),
            DroppingParticle = JsonFields.Text( name, "dropping-particle" ),
            NonDroppingParticle = particle,
            Suffix = JsonFields.Text( name, "suffix" ),
            CommaSuffix = IsTrue( JsonFields.Property( name, "comma-suffix" ) )
        };
    }

    /// <summary>Leading lowercase words of a family name, such as "van" in "van Gogh", are its non-dropping particle.</summary>
    private static ( string? Particle, string Family ) SplitParticle( string family )
    {
        var words = family.Split( ' ', StringSplitOptions.RemoveEmptyEntries );
        var count = words.TakeWhile( word => char.IsLower( word[ 0 ] ) ).Count();
        return count == 0 || count == words.Length ? ( null, family ) : ( string.Join( ' ', words[ .. count ] ), string.Join( ' ', words[ count .. ] ) );
    }

    private static bool IsTrue( JsonElement value ) => value.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.String => value.GetString() is "true" or "1",
        JsonValueKind.Number => value.TryGetInt32( out var number ) && number != 0,
        _ => false
    };

    private static CslDate? ReadDate( JsonElement date )
    {
        var circa = IsTrue( JsonFields.Property( date, "circa" ) );
        if ( JsonFields.Property( date, "date-parts" ) is { ValueKind: JsonValueKind.Array } parts )
        {
            var points = parts.EnumerateArray().Select( ReadPoint ).ToArray();
            if ( points.Length is 1 or 2 && points.All( point => point is not null ) )
            {
                var season = JsonFields.Text( date, "season", allowNumber: true );
                var seasonMonth = int.TryParse( season, NumberStyles.None, CultureInfo.InvariantCulture, out var number ) && number is >= 1 and <= 4 ? 12 + number : 0;
                return new( [ .. points.Select( point => point!.Value.Month == 0 && seasonMonth != 0 ? point.Value with
                {
                    Month = seasonMonth
                } : point.Value ) ],
                    Circa: circa );
            }
        }
        if ( JsonFields.Text( date, "literal" ) is { Length: > 0 } literal )
            return new( [], literal, circa );
        return JsonFields.Text( date, "raw" ) is { Length: > 0 } raw ? ParseRaw( raw ) with
        {
            Circa = circa
        } : null;
    }

    private static CslDatePoint? ReadPoint( JsonElement point )
    {
        if ( point.ValueKind != JsonValueKind.Array || point.GetArrayLength() is < 1 or > 3 )
            return null;
        var values = new int[ 3 ];
        var index = 0;
        foreach ( var text in point.EnumerateArray().Select( DatePartText ) )
        {
            if ( !int.TryParse( text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out values[ index ] ) )
                return null;
            index ++;
        }
        return values[ 1 ] is < 0 or > 16 || values[ 2 ] is < 0 or > 31 ? null : new( values[ 0 ], values[ 1 ], values[ 2 ] );
    }

    private static string? DatePartText( JsonElement part ) => part.ValueKind switch
    {
        JsonValueKind.String => part.GetString(),
        JsonValueKind.Number => part.GetRawText(),
        _ => null
    };

    /// <summary>
    /// A date written as text: an ISO date or a range of two separated by a slash, a RIS date (year/month/day), or else the
    /// literal text.
    /// </summary>
    private static CslDate ParseRaw( string raw )
    {
        var text = raw.Trim();
        if ( RisDate().Match( text ) is { Success: true } ris )
            return new( [ new( Number( ris.Groups[ 1 ] ), Number( ris.Groups[ 2 ] ), Number( ris.Groups[ 3 ] ) ) ] );
        var ends = text.Split( '/' );
        var points = ends.Select( end => IsoDate().Match( end.Trim() ) ).ToArray();
        if ( ends.Length is not ( 1 or 2 ) || !points.All( match => match.Success ) )
            return new( [], text );
        CslDatePoint[] parsed = [ .. points.Select( match => new CslDatePoint( Number( match.Groups[ 1 ] ), Number( match.Groups[ 2 ] ), Number( match.Groups[ 3 ] ) ) ) ];
        return parsed.All( point => point.Month is >= 0 and <= 12 && point.Day is >= 0 and <= 31 ) ? new( [ .. parsed ] ) : new( [], text );

        static int Number( Group group ) => group.Success ? int.Parse( group.Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture ) : 0;
    }

    /// <summary>The item ID that a project record renders under; the parts are escaped so that no two keys share an ID.</summary>
    public static string IdOf( BibliographicKey key ) => Escape( key.Provider ) + "/" + Escape( key.Library ) + "/" + Escape( key.Item );

    private static string Escape( string part ) => part.Replace( "%", "%25", StringComparison.Ordinal ).Replace( "/", "%2F", StringComparison.Ordinal );

    /// <summary>
    /// The CSL item for a project record's offline snapshot: its type, title, container, edition, dates, identifiers, language, publication
    /// (publisher, place, volume, issue, pages, series and address) and creators. A CSL variable outside the snapshot renders empty.
    /// </summary>
    public static CslItemData FromBibliographic( BibliographicItem item )
    {
        var metadata = item.Metadata;
        var variables = ImmutableDictionary.CreateBuilder<string, string>( StringComparer.Ordinal );
        ( string Name, string? Value )[] fields =
        [
            ( "title", metadata.Title ),
            ( "container-title", metadata.Container ),
            ( "edition", metadata.Edition ),
            ( "DOI", metadata.Doi ),
            ( "ISBN", metadata.Isbn ),
            ( "ISSN", metadata.Issn ),
            ( "language", metadata.Language ),
            .. BibliographicMetadata.Publication.Where( field => field.Variable != BibliographicMetadata.AccessedVariable ).Select( field => ( field.Variable, field.Read( metadata ) ) )
        ];
        foreach ( var ( name, value ) in fields )
        {
            if ( !string.IsNullOrWhiteSpace( value ) )
            {
                variables[ name ] = value.Trim();
            }
        }
        var names = metadata.Creators
            .GroupBy( creator => creator.Role, StringComparer.Ordinal )
            .ToImmutableDictionary( group => group.Key, group => group.Select( Name ).ToImmutableArray(), StringComparer.Ordinal );
        var dates = ImmutableDictionary.Create<string, CslDate>( StringComparer.Ordinal );
        if ( !string.IsNullOrWhiteSpace( metadata.Date ) )
        {
            dates = dates.Add( "issued", ParseRaw( metadata.Date ) );
        }
        if ( !string.IsNullOrWhiteSpace( metadata.AccessDate ) )
        {
            dates = dates.Add( BibliographicMetadata.AccessedVariable, ParseRaw( metadata.AccessDate ) );
        }
        var type = metadata.Type is { Length: > 0 } declared ? ImportedTypes.GetValueOrDefault( declared, declared ) : DefaultType;
        return new( IdOf( item.Key ), type, variables.ToImmutable(), names, dates );

        static CslName Name( BibliographicCreator creator )
        {
            if ( creator.Literal is not null )
            {
                return new()
                {
                    Literal = creator.Literal
                };
            }

            var ( particle, family ) = creator.Family is null ? ( null, null ) : SplitParticle( creator.Family );
            return new()
            {
                Family = family,
                Given = creator.Given,
                NonDroppingParticle = particle
            };
        }
    }
}
