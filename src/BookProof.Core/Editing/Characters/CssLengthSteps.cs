using System.Globalization;

namespace Vipl.BookProof.Core.Editing.Characters;

/// <summary>
/// Steps a CSS length or a unitless multiplier by an amount that suits its unit and keeps the unit the author chose.
/// A value that is not a single number with a known unit is left to the author.
/// </summary>
public static class CssLengthSteps
{
    private const double RelativeStep = 0.1;
    private const double AbsoluteStep = 1;
    private const double PercentStep = 10;
    private static readonly string[] Units = [ "rem", "em", "pt", "px", "%", "" ];

    /// <summary>
    /// The value one step above or below <paramref name="current"/>, never below <paramref name="minimum"/>; a blank value
    /// starts from <paramref name="start"/>, and a value that cannot be stepped is returned unchanged.
    /// </summary>
    public static string Step( string? current, string start, bool larger, double minimum = 0 )
    {
        var text = string.IsNullOrWhiteSpace( current ) ? start : current.Trim();
        foreach ( var unit in Units )
        {
            if ( text.EndsWith( unit, StringComparison.OrdinalIgnoreCase ) &&
                double.TryParse( text[ .. ^ unit.Length ], NumberStyles.Float, CultureInfo.InvariantCulture, out var number ) && double.IsFinite( number ) )
            {
                var step = unit.ToLowerInvariant() switch
                {
                    "pt" or "px" => AbsoluteStep,
                    "%" => PercentStep,
                    _ => RelativeStep
                };
                var next = Math.Max( minimum, Math.Round( number + ( larger ? step : - step ), 2 ) );
                return next.ToString( "0.##", CultureInfo.InvariantCulture ) + ( next == 0 && unit.Length == 0 ? "" : unit );
            }
        }

        return text;
    }
}
