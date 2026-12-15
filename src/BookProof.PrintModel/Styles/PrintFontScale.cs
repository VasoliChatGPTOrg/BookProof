using System.Globalization;

namespace Vipl.BookProof.PrintModel;

/// <summary>
/// How the absolute font sizes of a book follow the base size of a print profile (#447). A size the book states as an
/// absolute length or an absolute-size keyword is rewritten as a factor of the root font size (<c>rem</c>): a length by
/// its ratio to the size of the book's own body text, a keyword by the profile's font size scale relative to its
/// <c>medium</c> entry. The root font size is then the profile's base size, so every size keeps its proportion to the
/// body text. Relative sizes (<c>em</c>, percentages, <c>smaller</c>, <c>larger</c>) already follow and are not touched.
/// </summary>
/// <param name="SourceBasePoints">The size of the book's own body text in points; the CSS initial size of twelve points where the book states none.</param>
/// <param name="KeywordPoints">The sizes of the absolute-size keywords from <c>xx-small</c> to <c>xxx-large</c>, in points.</param>
public sealed record PrintFontScale( decimal SourceBasePoints, ImmutableArray<decimal> KeywordPoints )
{
    /// <summary>The CSS initial font size, <c>medium</c>: sixteen pixels.</summary>
    public const decimal InitialSizePoints = 12;

    private const string PointUnit = "pt", RootEmUnit = "rem";
    private const decimal MicrometersPerPoint = 25_400m / 72;

    /// <summary>The characters that start a quoted family, a list of families or a function, all of which follow the size.</summary>
    private static readonly char[] FamilyOrFunctionStart = [ '"', '\'', ',', '(' ];

    /// <summary>The place of <c>medium</c> among the keywords: the entry of the scale that stands for the base size.</summary>
    private const int MediumIndex = 3;

    /// <summary>The absolute-size keywords of CSS, smallest first; the font size scale states one size for each.</summary>
    public static ImmutableArray<string> Keywords { get; } = [ "xx-small", "x-small", "small", "medium", "large", "x-large", "xx-large", "xxx-large" ];

    /// <summary>The sizes a font size scale states: one positive number for each keyword, none smaller than the one before; null for any other text.</summary>
    public static ImmutableArray<decimal>? ParseScale( string text )
    {
        ArgumentNullException.ThrowIfNull( text );
        var sizes = ImmutableArray.CreateBuilder<decimal>();
        foreach ( var part in text.Split( [ ',', ';', ' ', '\t' ], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries ) )
        {
            if ( !decimal.TryParse( part, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var size ) || size <= 0 || ( sizes.Count > 0 && size < sizes[ ^ 1 ] ) )
                return null;
            sizes.Add( size );
        }

        return sizes.Count == Keywords.Length ? sizes.ToImmutable() : null;
    }

    /// <summary>An absolute font size as a factor of the root font size; null for a relative size or any other value, which stays as written.</summary>
    public string? Rescale( string value )
    {
        ArgumentNullException.ThrowIfNull( value );
        var text = value.Trim();
        var keyword = Keywords.IndexOf( text, StringComparer.OrdinalIgnoreCase );
        var factor = keyword >= 0 ? KeywordPoints[ keyword ] / KeywordPoints[ MediumIndex ] : Points( text ) / SourceBasePoints;
        return factor is > 0 ? factor.Value.ToString( "0.####", CultureInfo.InvariantCulture ) + RootEmUnit : null;
    }

    /// <summary>
    /// The <c>font</c> shorthand with its size rescaled as <see cref="Rescale"/> rescales a <c>font-size</c> (#592); null
    /// where the shorthand states no absolute size, such as a relative size or a system font keyword, so it stays as written.
    /// The size is the first part of the value that is a size, after the style, variant, weight and stretch keywords and
    /// before the family; a line height after it (<c>12pt/1.4</c>) is kept.
    /// </summary>
    public string? RescaleShorthand( string value )
    {
        ArgumentNullException.ThrowIfNull( value );
        var position = 0;
        while ( position < value.Length )
        {
            while ( position < value.Length && char.IsWhiteSpace( value[ position ] ) )
            {
                position ++;
            }

            var end = position;
            while ( end < value.Length && !char.IsWhiteSpace( value[ end ] ) )
            {
                end ++;
            }

            if ( end == position )
                return null;
            var part = value[ position .. end ];
            if ( part.IndexOfAny( FamilyOrFunctionStart ) >= 0 )
                return null;
            var sizeLength = part.IndexOf( '/', StringComparison.Ordinal ) is var slash and >= 0 ? slash : part.Length;
            var size = part[ .. sizeLength ];
            if ( Rescale( size ) is { } rescaled )
                return string.Concat( value.AsSpan( 0, position ), rescaled, value.AsSpan( position + sizeLength ) );
            if ( IsSize( size ) )
                return null;
            position = end;
        }

        return null;
    }

    /// <summary>Whether a part of a <c>font</c> shorthand is a size that stays as written: a length, a percentage or a relative keyword.</summary>
    private static bool IsSize( string part ) => part.Length > 0 && ( char.IsAsciiDigit( part[ 0 ] ) || part[ 0 ] is '.' or '+' or '-' ) && !part.All( char.IsAsciiDigit )
        || part.Equals( "smaller", StringComparison.OrdinalIgnoreCase ) || part.Equals( "larger", StringComparison.OrdinalIgnoreCase );

    /// <summary>An absolute length in points: exactly where it converts, else from the nearest micrometer.</summary>
    private static decimal? Points( string length ) => CssLengths.ToExact( length, PointUnit ) ?? ( CssLengths.ToMicrometers( length ) is { } micrometers ? micrometers / MicrometersPerPoint : null );
}
