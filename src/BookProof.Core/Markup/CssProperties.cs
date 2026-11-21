namespace BookProof.Core.Markup;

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
