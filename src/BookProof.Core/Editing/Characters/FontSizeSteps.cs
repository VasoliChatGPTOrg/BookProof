using System.Globalization;

namespace Vipl.BookProof.Core;

/// <summary>
/// The next larger or smaller font size for an explicit size, in that size's own unit. Points and pixels follow the usual
/// typographic ladder; em, rem and percent move in even steps. Text without one explicit size, including a mixed
/// selection, gets a size relative to what it inherits, so different sizes inside it keep their proportions.
/// </summary>
public static class FontSizeSteps
{
    private static readonly double[] PointLadder = [ 6, 7, 8, 9, 10, 10.5, 11, 12, 14, 16, 18, 20, 22, 24, 26, 28, 36, 48, 72 ];
    private static readonly double[] PixelLadder = [ 8, 9, 10, 11, 12, 13, 14, 16, 18, 20, 24, 28, 32, 36, 48, 64, 96 ];
    private const double RelativeStep = 0.1;
    private const double RelativeMinimum = 0.5;
    private const double RelativeMaximum = 4;
    private const double PercentStep = 10;

    /// <summary>The CSS value one step up or down from <paramref name="current"/>; a size at its limit stays there.</summary>
    public static string Step( string? current, bool larger )
    {
        if ( !TryRead( current, out var number, out var unit ) )
            return Format( 1 + ( larger ? RelativeStep : - RelativeStep ), "em" );
        return unit switch
        {
            "pt" => Format( Ladder( PointLadder, number, larger ), unit ),
            "px" => Format( Ladder( PixelLadder, number, larger ), unit ),
            "%" => Format( Math.Clamp( number + ( larger ? PercentStep : - PercentStep ), RelativeMinimum * 100, RelativeMaximum * 100 ), unit ),
            _ => Format( Math.Clamp( Math.Round( number + ( larger ? RelativeStep : - RelativeStep ), 2 ), RelativeMinimum, RelativeMaximum ), unit )
        };
    }

    private static bool TryRead( string? value, out double number, out string unit )
    {
        number = 0;
        unit = "";
        var text = value?.Trim().ToLowerInvariant() ?? "";
        foreach ( var candidate in new[]
        {
            "rem", "em", "pt", "px", "%"
        } )
        {
            if ( text.EndsWith( candidate, StringComparison.Ordinal ) &&
                double.TryParse( text[ .. ^ candidate.Length ], NumberStyles.Float, CultureInfo.InvariantCulture, out number ) && number > 0 && double.IsFinite( number ) )
            {
                unit = candidate;
                return true;
            }
        }
        return false;
    }

    private static double Ladder( double[] ladder, double current, bool larger )
    {
        const double tolerance = 0.001;
        if ( larger )
            return ladder.FirstOrDefault( step => step > current + tolerance, Math.Max( current, ladder[ ^ 1 ] ) );
        return ladder.LastOrDefault( step => step < current - tolerance, Math.Min( current, ladder[ 0 ] ) );
    }

    private static string Format( double number, string unit ) => number.ToString( "0.##", CultureInfo.InvariantCulture ) + unit;
}
