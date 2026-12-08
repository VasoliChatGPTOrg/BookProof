using System.Collections.Frozen;
using System.Globalization;

namespace Vipl.BookProof.Core.Markup;

public static class CssProperties
{
    public static bool HidesContent( string? display, string? visibility ) => display == "none" || visibility is "hidden" or "collapse";

    public const string FontFamily = "font-family";
    public const string FontSize = "font-size";
    public const string FontWeight = "font-weight";
    public const string FontStyle = "font-style";
    public const string FontVariant = "font-variant";
    public const string FontVariantCaps = "font-variant-caps";
    public const string Font = "font";
    public const string LineHeight = "line-height";
    public const string TextAlign = "text-align";
    public const string TextIndent = "text-indent";
    public const string TextDecoration = "text-decoration";
    public const string TextTransform = "text-transform";
    public const string LetterSpacing = "letter-spacing";
    public const string WordSpacing = "word-spacing";
    public const string WhiteSpace = "white-space";
    public const string VerticalAlign = "vertical-align";
    public const string Color = "color";
    public const string BackgroundColor = "background-color";
    public const string Margin = "margin";
    public const string MarginTop = "margin-top";
    public const string MarginBottom = "margin-bottom";
    public const string MarginLeft = "margin-left";
    public const string MarginRight = "margin-right";
    public const string Padding = "padding";
    public const string PaddingTop = "padding-top";
    public const string PaddingBottom = "padding-bottom";
    public const string PaddingLeft = "padding-left";
    public const string PaddingRight = "padding-right";
    public const string Border = "border";
    public const string BorderTop = "border-top";
    public const string BorderBottom = "border-bottom";
    public const string BorderLeft = "border-left";
    public const string BorderRight = "border-right";
    public const string BorderCollapse = "border-collapse";
    public const string BorderSpacing = "border-spacing";
    public const string BorderColor = "border-color";
    public const string BorderWidth = "border-width";
    public const string BorderStyle = "border-style";
    public const string Width = "width";
    public const string Height = "height";
    public const string MaxWidth = "max-width";
    public const string MaxHeight = "max-height";
    public const string MinWidth = "min-width";
    public const string Display = "display";
    public const string Visibility = "visibility";
    public const string BreakBefore = "break-before";
    public const string BreakAfter = "break-after";
    public const string BreakInside = "break-inside";
    public const string PageBreakBefore = "page-break-before";
    public const string PageBreakAfter = "page-break-after";
    public const string PageBreakInside = "page-break-inside";
    public const string Orphans = "orphans";
    public const string Widows = "widows";
    public const string ListStyle = "list-style";
    public const string ListStyleType = "list-style-type";
    public const string ListStylePosition = "list-style-position";
    public const string Hyphens = "hyphens";
    public const string EpubHyphens = "-epub-hyphens";
    public const string WebkitHyphens = "-webkit-hyphens";
    public const string CounterReset = "counter-reset";
    public const string CounterIncrement = "counter-increment";
    public const string Content = "content";
    public const string Src = "src";
    public const string Columns = "columns";
    public const string ColumnCount = "column-count";
    public const string ColumnGap = "column-gap";
}

/// <summary>The CSS Paged Media names print reads: the page size, its keywords and orientations, and the media a print uses.</summary>
public static class CssPagedMedia
{
    /// <summary>
    /// The page size, a descriptor of <c>@page</c> rules only. It is not among <see cref="CssProperties"/>, so completion
    /// does not offer it in style rules, where it means nothing.
    /// </summary>
    public const string Size = "size";

    /// <summary>The size that leaves the page to the renderer.</summary>
    public const string AutoSize = "auto";

    public const string Portrait = "portrait";
    public const string Landscape = "landscape";

    public static ImmutableArray<string> Orientations { get; } = [ Portrait, Landscape ];

    /// <summary>The media types whose rules apply to a print.</summary>
    public static ImmutableArray<string> PrintMediaTypes { get; } = [ "print", "all" ];

    /// <summary>The page-size keywords of CSS Paged Media Level 3; each names one paper format, in portrait.</summary>
    public static ImmutableArray<string> PageSizes { get; } = [ "A5", "A4", "A3", "B5", "B4", "JIS-B5", "JIS-B4", "letter", "legal", "ledger" ];
}

/// <summary>The keywords of <c>hyphens</c> and its prefixed forms: no hyphenation, breaks only where the text marks them, or automatic.</summary>
public static class CssHyphens
{
    private const string None = "none";
    public const string Manual = "manual";
    public const string Auto = "auto";

    public static ImmutableArray<string> Keywords { get; } = [ None, Manual, Auto ];
}

/// <summary>
/// The absolute CSS length units, which CSS defines exactly by the inch: 1in = 2.54cm = 25.4mm = 101.6Q = 72pt = 6pc = 96px.
/// Relative units need a font or a viewport and have no length of their own.
/// </summary>
public static class CssLengths
{
    /// <summary>Micrometers in one unit as a numerator over a denominator, so that every unit stays exact.</summary>
    private static readonly FrozenDictionary<string, ( long Micrometers, long Per )> UnitSizes = new Dictionary<string, ( long, long )>
    {
        [ "mm" ] = ( 1_000, 1 ),
        [ "cm" ] = ( 10_000, 1 ),
        [ "q" ] = ( 250, 1 ),
        [ "in" ] = ( 25_400, 1 ),
        [ "pt" ] = ( 25_400, 72 ),
        [ "pc" ] = ( 25_400, 6 ),
        [ "px" ] = ( 25_400, 96 )
    }.ToFrozenDictionary( StringComparer.OrdinalIgnoreCase );

    /// <summary>The largest number read as a length: a million of any unit, far beyond any page or font.</summary>
    private const decimal LargestNumber = 1_000_000m;

    /// <summary>
    /// The most decimal places an exact length has, as written and as converted. A conversion that would need more never
    /// ends, as ten points in pixels; with <see cref="LargestNumber"/> it keeps every product inside decimal precision, so
    /// the check that the conversion multiplies back is itself exact.
    /// </summary>
    private const int MaximumScale = 12;

    /// <summary>An absolute length in whole micrometers, the nearest one; null for a relative length or any other value.</summary>
    public static long? ToMicrometers( string value ) => Measured( value ) is var ( number, ( micrometers, per ) )
        ? ( long ) Math.Round( number * micrometers / per, MidpointRounding.AwayFromZero )
        : null;

    /// <summary>
    /// An absolute length in another absolute unit when it converts exactly, as nine points are twelve pixels; null when it
    /// would need rounding, as ten points in pixels would, and for a relative length or any other value.
    /// </summary>
    public static decimal? ToExact( string value, string unit )
    {
        if ( Measured( value ) is not var ( number, ( micrometers, per ) ) || number.Scale > MaximumScale || !UnitSizes.TryGetValue( unit, out var target ) )
            return null;
        var exact = number * micrometers * target.Per;
        var divisor = per * target.Micrometers;
        var converted = decimal.Round( exact / divisor, MaximumScale );
        return converted * divisor == exact ? converted : null;
    }

    /// <summary>
    /// The number and the size of the unit of an absolute length; a bare zero needs no unit. A number beyond
    /// <see cref="LargestNumber"/> is no length a page or a font has, and is not read.
    /// </summary>
    private static ( decimal Number, ( long Micrometers, long Per ) Unit )? Measured( string value )
    {
        var text = value.Trim();
        var unitStart = text.Length;
        while ( unitStart > 0 && char.IsAsciiLetter( text[ unitStart - 1 ] ) )
        {
            unitStart --;
        }

        if ( !decimal.TryParse( text[ .. unitStart ], NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number )
            || Math.Abs( number ) > LargestNumber )
            return null;
        if ( unitStart == text.Length )
            return number == 0 ? ( 0, UnitSizes[ "mm" ] ) : null;
        return UnitSizes.TryGetValue( text[ unitStart .. ], out var unit ) ? ( number, unit ) : null;
    }
}

/// <summary>The CSS generic font families, which every renderer maps to a face of its own.</summary>
public static class CssFontFamilies
{
    public const string Serif = "serif";
    public const string SansSerif = "sans-serif";
    public const string Monospace = "monospace";
    public const string Cursive = "cursive";
    public const string Fantasy = "fantasy";
    public const string SystemUi = "system-ui";

    public static ImmutableArray<string> Generic { get; } = [ Serif, SansSerif, Monospace, Cursive, Fantasy, SystemUi ];

    public static bool IsGeneric( string family ) => Generic.Contains( family, StringComparer.OrdinalIgnoreCase );
}

/// <summary>
/// The CSS names completion offers: the properties the editor knows, the keywords each takes, and the at-rules.
/// It is a writing aid, not a validator: a name missing here is not thereby invalid CSS.
/// </summary>
public static class CssVocabulary
{
    /// <summary>The keywords the print settings declare: the automatic value of a size or break, and a break to avoid.</summary>
    internal const string Auto = "auto", Avoid = "avoid";

    private const string None = "none", Normal = "normal", Always = "always", Left = "left", Right = "right", Center = "center";
    private static readonly ImmutableArray<string> BreakKeywords = [ Auto, Avoid, Always, "page", Left, Right, "column" ];
    private static readonly ImmutableArray<string> BreakInsideKeywords = [ Auto, Avoid, "avoid-page", "avoid-column" ];
    private static readonly ImmutableArray<string> LineStyles = [ None, "hidden", "dotted", "dashed", "solid", "double", "groove", "ridge", "inset", "outset" ];
    private static readonly ImmutableArray<string> Lengths = [ Auto ];

    private static readonly ImmutableArray<string> NamedColors =
        [ "black", "silver", "gray", "white", "maroon", "red", "purple", "fuchsia", "green", "lime", "olive", "yellow", "navy", "blue", "teal", "aqua", "transparent", "currentcolor" ];

    private static readonly FrozenDictionary<string, ImmutableArray<string>> PropertyKeywords = new Dictionary<string, ImmutableArray<string>>
    {
        [ CssProperties.FontFamily ] = CssFontFamilies.Generic,
        [ CssProperties.FontSize ] = [ "xx-small", "x-small", "small", "medium", "large", "x-large", "xx-large", "smaller", "larger" ],
        [ CssProperties.FontWeight ] = [ Normal, "bold", "bolder", "lighter" ],
        [ CssProperties.FontStyle ] = [ Normal, "italic", "oblique" ],
        [ CssProperties.FontVariant ] = [ Normal, "small-caps" ],
        [ CssProperties.FontVariantCaps ] = [ Normal, "small-caps", "all-small-caps", "petite-caps", "all-petite-caps", "unicase", "titling-caps" ],
        [ CssProperties.LineHeight ] = [ Normal ],
        [ CssProperties.TextAlign ] = [ Left, Right, Center, "justify", "start", "end" ],
        [ CssProperties.TextDecoration ] = [ None, "underline", "overline", "line-through" ],
        [ CssProperties.TextTransform ] = [ None, "capitalize", "uppercase", "lowercase" ],
        [ CssProperties.LetterSpacing ] = [ Normal ],
        [ CssProperties.WordSpacing ] = [ Normal ],
        [ CssProperties.WhiteSpace ] = [ Normal, "nowrap", "pre", "pre-wrap", "pre-line" ],
        [ CssProperties.VerticalAlign ] = [ "baseline", "sub", "super", "top", "text-top", "middle", "bottom", "text-bottom" ],
        [ CssProperties.Color ] = NamedColors,
        [ CssProperties.BackgroundColor ] = NamedColors,
        [ CssProperties.BorderColor ] = NamedColors,
        [ CssProperties.BorderStyle ] = LineStyles,
        [ CssProperties.BorderCollapse ] = [ "collapse", "separate" ],
        [ CssProperties.BorderWidth ] = [ "thin", "medium", "thick" ],
        [ CssProperties.Margin ] = Lengths,
        [ CssProperties.MarginTop ] = Lengths,
        [ CssProperties.MarginBottom ] = Lengths,
        [ CssProperties.MarginLeft ] = Lengths,
        [ CssProperties.MarginRight ] = Lengths,
        [ CssProperties.Width ] = Lengths,
        [ CssProperties.Height ] = Lengths,
        [ CssProperties.MaxWidth ] = [ None ],
        [ CssProperties.MaxHeight ] = [ None ],
        [ CssProperties.Display ] = [ "block", "inline", "inline-block", "list-item", "table", "table-row", "table-cell", "flex", "grid", None ],
        [ CssProperties.Visibility ] = [ "visible", "hidden", "collapse" ],
        [ CssProperties.BreakBefore ] = BreakKeywords,
        [ CssProperties.BreakAfter ] = BreakKeywords,
        [ CssProperties.BreakInside ] = BreakInsideKeywords,
        [ CssProperties.PageBreakBefore ] = [ Auto, Always, Avoid, Left, Right ],
        [ CssProperties.PageBreakAfter ] = [ Auto, Always, Avoid, Left, Right ],
        [ CssProperties.PageBreakInside ] = [ Auto, Avoid ],
        [ CssProperties.ListStyleType ] = [ None, "disc", "circle", "square", "decimal", "decimal-leading-zero", "lower-roman", "upper-roman", "lower-alpha", "upper-alpha", "lower-greek" ],
        [ CssProperties.ListStylePosition ] = [ "inside", "outside" ],
        [ CssProperties.Hyphens ] = CssHyphens.Keywords,
        [ CssProperties.EpubHyphens ] = CssHyphens.Keywords,
        [ CssProperties.WebkitHyphens ] = CssHyphens.Keywords,
        [ CssProperties.Content ] = [ None, Normal, "open-quote", "close-quote", "no-open-quote", "no-close-quote" ]
    }.ToFrozenDictionary( StringComparer.Ordinal );

    /// <summary>Every property name the editor's own features read or write.</summary>
    public static ImmutableArray<string> Properties { get; } =
    [
        .. typeof( CssProperties )
            .GetFields( System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static )
            .Where( field => field.IsLiteral && field.FieldType == typeof( string ) )
            .Select( field => ( string ) field.GetRawConstantValue()! )
    ];

    /// <summary>The keyword that takes the parent element's value.</summary>
    public const string Inherit = "inherit";

    /// <summary>The CSS-wide keyword that gives a property its initial value instead of an inherited or stated one.</summary>
    public const string Initial = "initial";

    /// <summary>Keywords every property accepts.</summary>
    public static ImmutableArray<string> GlobalKeywords { get; } = [ Inherit, Initial, "unset" ];

    public static ImmutableArray<string> AtRules { get; } =
        [ CssRules.CharsetRule, CssRules.FontFaceRule, CssRules.ImportRule, "@media", CssRules.NamespaceRule, "@page", "@supports" ];

    /// <summary>The keywords <paramref name="property"/> takes, or empty when the editor knows none for it.</summary>
    public static ImmutableArray<string> Keywords( string property ) => PropertyKeywords.GetValueOrDefault( property, [] );

    /// <summary>Whether a block with this prelude holds rules (as <c>@media</c> does) rather than declarations.</summary>
    public static bool GroupsRules( ReadOnlySpan<char> prelude )
    {
        var rule = prelude.TrimStart();
        return rule.StartsWith( "@media", StringComparison.OrdinalIgnoreCase ) || rule.StartsWith( "@supports", StringComparison.OrdinalIgnoreCase );
    }
}
