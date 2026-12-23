using System.Globalization;

namespace Vipl.BookProof.PrintModel;

/// <summary>What the minimum line height does with one line height the book states.</summary>
public enum PrintLineHeightComparison
{
    /// <summary>The line height is at or above the minimum, or comes from the parent element, which is compared itself; it stays as written.</summary>
    Kept,

    /// <summary>The line height is below the minimum and is written as the minimum in its own unit.</summary>
    Raised,

    /// <summary>
    /// The line height cannot be compared with a factor of the font size: an absolute length, <c>normal</c>, a function
    /// such as <c>var()</c> or <c>calc()</c>, or a value this reader does not take. It stays as written and is reported.
    /// </summary>
    NotCompared
}

/// <summary>
/// Issue #587 (element/class-specific minimum line height; author overrides preserved): the minimum line height
/// (<c>minLeading</c>) as it applies to the line heights the book states for its own elements and classes, beyond the body
/// text that <see cref="PrintParagraphStyle"/> covers. Only a minimum the profile states raises the book; the default never
/// changes it, as for the body text. A line height below the minimum is written as the minimum in the unit the book used,
/// so a unitless factor stays a factor that descendants inherit, and a percentage or an <c>em</c> length stays a length
/// computed on the element; its importance is kept, so the cascade between the book's rules is the book's. A line height
/// at or above the minimum is left exactly as written.
/// </summary>
public sealed record PrintLineHeightFloor( decimal Factor )
{
    /// <summary>The key of the minimum line height, a percentage of the font size.</summary>
    public const string SettingKey = "minLeading";

    /// <summary>The minimum is a percentage of the font size; a line height factor is a multiple of it.</summary>
    private const decimal PercentPerFactor = 100;

    private const string PercentUnit = "%", EmUnit = "em", RootEmUnit = "rem";

    /// <summary>The minimum line height of a profile as a factor of the font size, stated or the default.</summary>
    public static decimal Minimum( PrintProfile profile )
    {
        ArgumentNullException.ThrowIfNull( profile );
        return PrintProfiles.Value( profile, SettingKey ).Number / PercentPerFactor;
    }

    /// <summary>The minimum a profile states for the book's own line heights, or null where it states none or zero.</summary>
    public static PrintLineHeightFloor? Read( PrintProfile profile )
    {
        ArgumentNullException.ThrowIfNull( profile );
        var minimum = Minimum( profile );
        return PrintProfiles.States( profile, SettingKey ) && minimum > 0 ? new( minimum ) : null;
    }

    /// <summary>
    /// A line height value as a factor of the element's font size: a unitless number, a percentage or an <c>em</c> length;
    /// null for every other value, which is not compared.
    /// </summary>
    private static decimal? FactorOf( string value )
    {
        ArgumentNullException.ThrowIfNull( value );
        var ( number, unit ) = Split( value.Trim() );
        if ( number is null )
            return null;
        return unit switch
        {
            "" => number,
            PercentUnit => number / PercentPerFactor,
            EmUnit => number,
            _ => null
        };
    }

    /// <summary>What the minimum does with a line height value written without its importance mark, and the value as the print writes it.</summary>
    public ( PrintLineHeightComparison Comparison, string Value ) Compare( string value )
    {
        ArgumentNullException.ThrowIfNull( value );
        var trimmed = value.Trim();
        if ( CssVocabulary.GlobalKeywords.Any( keyword => keyword != CssVocabulary.Initial && keyword.Equals( trimmed, StringComparison.OrdinalIgnoreCase ) ) )
            return ( PrintLineHeightComparison.Kept, value );
        if ( FactorOf( trimmed ) is not { } factor )
            return ( PrintLineHeightComparison.NotCompared, value );
        if ( factor >= Factor )
            return ( PrintLineHeightComparison.Kept, value );
        var unit = Split( trimmed ).Unit;
        var amount = unit == PercentUnit ? Factor * PercentPerFactor : Factor;
        return ( PrintLineHeightComparison.Raised, amount.ToString( "0.####", CultureInfo.InvariantCulture ) + unit );
    }

    /// <summary>A non-negative number and its unit in lower case; the number is null where the value starts with none.</summary>
    private static ( decimal? Number, string Unit ) Split( string value )
    {
        var end = 0;
        while ( end < value.Length && ( char.IsAsciiDigit( value[ end ] ) || value[ end ] == '.' ) )
        {
            end ++;
        }

        var unit = value[ end .. ].ToLowerInvariant();
        if ( end == 0 || unit == RootEmUnit || !decimal.TryParse( value.AsSpan( 0, end ), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number ) )
            return ( null, unit );
        return ( number, unit );
    }
}
