using System.Globalization;
using static Vipl.BookProof.References.CslVocabulary;

namespace Vipl.BookProof.References;

/// <summary>
/// Renders CSL dates: localized and style-defined formats, date parts, seasons, eras, ranges that share their larger parts, and
/// the year suffix that disambiguates works of one author and year.
/// </summary>
internal static class CslDates
{
    private const string DefaultRangeDelimiter = "–";
    private const string YearPart = "year";
    private const string MonthPart = "month";
    private const string DayPart = "day";
    private const int FirstSeason = 13;
    private const int ShortYearModulus = 100;
    private const int EraYearLimit = 1000;

    private static readonly string[] PrefixAttribute = [ "prefix" ];
    private static readonly string[] SuffixAttribute = [ "suffix" ];

    private static readonly string[] PartOrder = [ YearPart, MonthPart, DayPart ];

    internal static CslResult Render( CslEvaluator evaluator, CslElement element, CslScope scope )
    {
        if ( element[ "variable" ] is not { } variable || scope.Suppressed.Contains( variable ) ||
            !scope.Item.Dates.TryGetValue( variable, out var date ) || date.IsEmpty )
            return CslResult.Empty( called: true );
        scope.Rendered( variable );
        if ( date.Points.IsDefaultOrEmpty )
            return evaluator.Decorate( element, CslResult.Of( CslOutput.RichText( date.Literal! ), called: true, hasContent: true ), scope );

        var ( parts, delimiter ) = Format( evaluator, element );
        var segments = date.Points.Length == 2 && date.Points[ 0 ] != date.Points[ 1 ]
            ? Range( evaluator, parts, delimiter, date.Points[ 0 ], date.Points[ 1 ], scope )
            : Point( evaluator, parts, delimiter, date.Points[ 0 ], scope, false, false );
        return evaluator.Decorate( element, CslResult.Of( segments, called: true, hasContent: !CslOutput.IsEmpty( segments ) ), scope );
    }

    /// <summary>
    /// The date parts to render and their delimiter. A localized date takes the locale's parts, limited by date-parts and
    /// adjusted by the style's own date-part elements; another date takes the style's date-part elements.
    /// </summary>
    private static ( List<CslElement> Parts, string? Delimiter ) Format( CslEvaluator evaluator, CslElement element )
    {
        if ( element[ "form" ] is not { } form || evaluator.Locale.DateFormat( form ) is not { } localized )
            return ( [ .. element.ChildrenNamed( Elements.DatePart ) ], element[ "delimiter" ] );
        var included = ( element[ "date-parts" ] ?? "year-month-day" ) switch
        {
            "year" => 1,
            "year-month" => 2,
            _ => 3
        };
        var parts = new List<CslElement>();
        foreach ( var part in localized.ChildrenNamed( Elements.DatePart ) )
        {
            if ( Array.IndexOf( PartOrder, part[ "name" ] ) is var rank && ( rank < 0 || rank >= included ) )
                continue;
            var adjustment = element.ChildrenNamed( Elements.DatePart ).FirstOrDefault( child => child[ "name" ] == part[ "name" ] );
            var attributes = adjustment is null ? part.Attributes
                : part.Attributes.SetItems( adjustment.Attributes.Where( attribute => attribute.Key is not ( "prefix" or "suffix" ) ) );
            parts.Add( part with
            {
                Attributes = attributes
            } );
        }
        return ( parts, localized[ "delimiter" ] );
    }

    private static List<CslSegment> Point( CslEvaluator evaluator, List<CslElement> parts, string? delimiter, CslDatePoint point, CslScope scope,
        bool dropFirstPrefix, bool dropLastSuffix )
    {
        var rendered = parts
            .Select( ( part, index ) => Part( evaluator, part, point, scope, dropFirstPrefix && index == 0, dropLastSuffix && index == parts.Count - 1 ) )
            .ToList();
        return CslOutput.Join( rendered, delimiter );
    }

    /// <summary>
    /// A range renders the parts that differ, from the largest differing part down, for both ends around the range delimiter of
    /// that part, and the shared larger parts once, in the format's order. A format whose differing parts are not adjacent renders
    /// both full dates.
    /// </summary>
    private static List<CslSegment> Range( CslEvaluator evaluator, List<CslElement> parts, string? delimiter, CslDatePoint start, CslDatePoint end, CslScope scope )
    {
        var largest = start.Year != end.Year ? 0 : start.Month != end.Month ? 1 : 2;
        var differing = parts
            .Select( ( part, index ) => ( part, index ) )
            .Where( entry => Differs( entry.part ) )
            .Select( entry => entry.index )
            .ToArray();
        var rangeDelimiter = parts.FirstOrDefault( part => part[ "name" ] == PartOrder[ largest ] )?[ "range-delimiter" ] ?? DefaultRangeDelimiter;
        if ( differing.Length == 0 || differing[ ^ 1 ] - differing[ 0 ] != differing.Length - 1 )
        {
            var startDate = Point( evaluator, parts, delimiter, start, scope, false, true );
            return [ .. startDate, new( rangeDelimiter ), .. Point( evaluator, parts, delimiter, end, scope, true, false ) ];
        }

        var block = parts.GetRange( differing[ 0 ], differing.Length );
        List<CslSegment> range =
        [
            .. Point( evaluator, block, delimiter, start, scope, false, true ),
            new( rangeDelimiter ),
            .. Point( evaluator, block, delimiter, end, scope, true, false )
        ];
        var before = Point( evaluator, parts.GetRange( 0, differing[ 0 ] ), delimiter, start, scope, false, false );
        var after = Point( evaluator, parts.GetRange( differing[ ^ 1 ] + 1, parts.Count - differing[ ^ 1 ] - 1 ), delimiter, start, scope, false, false );
        return CslOutput.Join( [ before, range, after ], delimiter );
        bool Differs( CslElement part ) => Array.IndexOf( PartOrder, part[ "name" ] ) >= largest;
    }

    private static List<CslSegment> Part( CslEvaluator evaluator, CslElement part, CslDatePoint point, CslScope scope, bool dropPrefix, bool dropSuffix )
    {
        var form = part[ "form" ];
        var text = part[ "name" ] switch
        {
            YearPart => Year( evaluator, point.Year, form, scope ),
            MonthPart => Month( evaluator, point.Month, form ),
            DayPart => Day( evaluator, point.Day, form ),
            _ => ""
        };
        if ( text.Length == 0 )
            return [];
        var adjusted = part with
        {
            Attributes = part.Attributes.RemoveRange( [ .. dropPrefix ? PrefixAttribute : [], .. dropSuffix ? SuffixAttribute : [] ] )
        };
        return evaluator.Decorate( adjusted, CslResult.Of( [ new( text ) ] ), scope ).Segments;
    }

    private static string Year( CslEvaluator evaluator, int year, string? form, CslScope scope )
    {
        var text = form == "short" ? ( Math.Abs( year ) % ShortYearModulus ).ToString( "00", CultureInfo.InvariantCulture )
            : Math.Abs( year ).ToString( CultureInfo.InvariantCulture );
        switch ( year )
        {
            case < 0:
                text += evaluator.Locale.Term( "bc" );
                break;
            case > 0 and < EraYearLimit:
                text += evaluator.Locale.Term( "ad" );
                break;
        }
        if ( evaluator.Style.RendersYearSuffix || scope is not { YearSuffixPlaced: false, SortKey: null } ||
             !evaluator.YearSuffixes.TryGetValue( scope.Item.Id, out var suffix ) )
            return text;
        scope.YearSuffixPlaced = true;
        return text + suffix;
    }

    private static string Month( CslEvaluator evaluator, int month, string? form )
    {
        return month switch
        {
            >= FirstSeason => evaluator.Locale.Term( "season-" + ( month - FirstSeason + 1 ).ToString( "00", CultureInfo.InvariantCulture ) ) ?? "",
            <= 0 => "",
            _ => MonthOfYear( evaluator, month, form )
        };
    }

    private static string MonthOfYear( CslEvaluator evaluator, int month, string? form ) => form switch
    {
        "numeric" => month.ToString( CultureInfo.InvariantCulture ),
        "numeric-leading-zeros" => month.ToString( "00", CultureInfo.InvariantCulture ),
        _ => evaluator.Locale.Term( "month-" + month.ToString( "00", CultureInfo.InvariantCulture ), form == "short" ? "short" : "long" ) ?? ""
    };

    private static string Day( CslEvaluator evaluator, int day, string? form )
    {
        if ( day <= 0 )
            return "";
        return form switch
        {
            "numeric-leading-zeros" => day.ToString( "00", CultureInfo.InvariantCulture ),
            "ordinal" when day == 1 || !evaluator.Locale.LimitDayOrdinalsToDayOne =>
                day.ToString( CultureInfo.InvariantCulture ) + evaluator.Locale.Ordinal( day ),
            _ => day.ToString( CultureInfo.InvariantCulture )
        };
    }

    /// <summary>A sort key that orders dates chronologically, ranges by start and then end; a literal date sorts after dated ones.</summary>
    internal static string SortKey( CslDate date )
    {
        const int yearOffset = 100_000;
        if ( date.Points.IsDefaultOrEmpty )
            return "~" + date.Literal;
        return string.Join( "/",
            date.Points.Select( point => ( point.Year + yearOffset ).ToString( "000000", CultureInfo.InvariantCulture ) +
            point.Month.ToString( "00", CultureInfo.InvariantCulture ) + point.Day.ToString( "00", CultureInfo.InvariantCulture ) ) );
    }
}
