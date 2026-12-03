using System.Collections.Frozen;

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
    private const string Auto = "auto", None = "none", Normal = "normal", Avoid = "avoid", Always = "always", Left = "left", Right = "right", Center = "center";
    private static readonly ImmutableArray<string> BreakKeywords = [ Auto, Avoid, Always, "page", Left, Right, "column" ];
    private static readonly ImmutableArray<string> BreakInsideKeywords = [ Auto, Avoid, "avoid-page", "avoid-column" ];
    private static readonly ImmutableArray<string> HyphenKeywords = [ None, "manual", Auto ];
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
        [ CssProperties.Hyphens ] = HyphenKeywords,
        [ CssProperties.EpubHyphens ] = HyphenKeywords,
        [ CssProperties.WebkitHyphens ] = HyphenKeywords,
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

    /// <summary>Keywords every property accepts.</summary>
    public static ImmutableArray<string> GlobalKeywords { get; } = [ "inherit", "initial", "unset" ];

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
