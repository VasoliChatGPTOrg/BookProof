using System.Globalization;

namespace Vipl.BookProof.Core;

/// <summary>How a print spaces its paragraphs.</summary>
public enum PrintParagraphSpacing
{
    /// <summary>The space before and after a paragraph that the profile, the book or the default states.</summary>
    Stated,

    /// <summary>No space between paragraphs (<c>noParaSpace</c>).</summary>
    None,

    /// <summary>One blank line of a stated size between paragraphs (<c>blankLine</c>, <c>blankLineSize</c>).</summary>
    BlankLine
}

/// <summary>Which of the line-height settings decides the line height of the body text.</summary>
public enum PrintLineHeightRule
{
    /// <summary>The book's own line height: the profile states none and the book's CSS states one at or above the minimum the profile asks for.</summary>
    Book,

    /// <summary>The leading factor (<c>leading</c>) of the profile or the default.</summary>
    Normal,

    /// <summary>The minimum (<c>minLeading</c>), because the leading that would apply is lower.</summary>
    Minimum,

    /// <summary>The exact line height (<c>exactLine</c>), which wins over the leading and the minimum.</summary>
    Exact
}

/// <summary>
/// The paragraph settings of a print profile as CSS for the print engine (#448): leading, minimum and exact line height,
/// alignment, first-line indent, the space before and after a paragraph and the two spacing modes.
/// <list type="bullet">
/// <item>The book is preserved unless the profile overrides it. A value the profile states is an important declaration
/// of the user stylesheet, which wins over the book's CSS. A value nothing states is the application default as a normal
/// user declaration, which every declaration of the book wins over. A value the book's CSS states is left to the book.</item>
/// <item>Line height: an exact height above zero wins, in points. Otherwise the leading factor applies, raised to the
/// minimum (a percentage of the font size) where it is lower. A leading the book states is raised only when the profile
/// states the minimum itself; the default minimum never changes a book. The override covers the body and the paragraph
/// element; an element with a line height of its own in the book keeps it, so the author's block structure is not lost.</item>
/// <item>Alignment, indent and spacing overrides cover the paragraph element only. Units are those of the settings: a
/// unitless factor, points, CSS pixels and em.</item>
/// <item>The spacing modes exclude each other: without paragraph spacing both margins are zero; with a blank line the
/// margin after a paragraph is the stated size and the margin before it is zero. Either mode wins over the space before
/// and after. With both switched on neither applies and <see cref="SpacingModesConflict"/> reports it.</item>
/// </list>
/// The default leading is declared on the root element, so that the book's own declaration on the root, the body or any
/// element wins by the cascade and by inheritance. The default alignment and indent are not declared: they are what the
/// engine does anyway, in the direction of the text.
/// </summary>
public sealed record PrintParagraphStyle( PrintLineHeightRule LineHeightRule, string? LineHeight, PrintParagraphSpacing Spacing, bool SpacingModesConflict, string Css )
{
    private const string LeadingKey = "leading", MinimumLeadingKey = "minLeading", ExactLineKey = "exactLine", AlignKey = "align", IndentKey = "indent";
    private const string SpaceBeforeKey = "spaceBefore", SpaceAfterKey = "spaceAfter", NoSpacingKey = "noParaSpace", BlankLineKey = "blankLine", BlankLineSizeKey = "blankLineSize";

    /// <summary>The minimum leading is a percentage of the font size; the leading is a factor of it.</summary>
    private const decimal PercentPerFactor = 100;

    private const string RootSelector = HtmlTags.Html, BodyTextSelector = HtmlTags.Body + ", " + HtmlTags.Paragraph, ParagraphSelector = HtmlTags.Paragraph;
    private const string Important = " !important", PointUnit = "pt", PixelUnit = "px", EmUnit = "em", Zero = "0";

    /// <summary>The settings read here, by key.</summary>
    public static ImmutableArray<string> SettingKeys { get; } =
        [ LeadingKey, MinimumLeadingKey, ExactLineKey, AlignKey, IndentKey, SpaceBeforeKey, SpaceAfterKey, NoSpacingKey, BlankLineKey, BlankLineSizeKey ];

    /// <summary>The paragraph style of a profile for a book whose CSS states what <paramref name="author"/> holds.</summary>
    public static PrintParagraphStyle Read( PrintProfile profile, PrintAuthorStyle author )
    {
        ArgumentNullException.ThrowIfNull( profile );
        ArgumentNullException.ThrowIfNull( author );
        var rules = new List<string>();
        var ( rule, lineHeight ) = LineHeightOf( profile, author, rules );
        Inherited( profile, author, AlignKey, CssProperties.TextAlign, value => value.Text, rules );
        Inherited( profile, author, IndentKey, CssProperties.TextIndent, value => Number( value.Number ) + PixelUnit, rules );

        var none = PrintProfiles.Value( profile, NoSpacingKey ).Flag;
        var blankLine = PrintProfiles.Value( profile, BlankLineKey ).Flag;
        var spacing = none == blankLine ? PrintParagraphSpacing.Stated : none ? PrintParagraphSpacing.None : PrintParagraphSpacing.BlankLine;
        if ( spacing == PrintParagraphSpacing.Stated )
        {
            Margin( profile, author, SpaceBeforeKey, CssProperties.MarginTop, rules );
            Margin( profile, author, SpaceAfterKey, CssProperties.MarginBottom, rules );
        }
        else
        {
            var after = spacing == PrintParagraphSpacing.None ? Zero : Number( PrintProfiles.Value( profile, BlankLineSizeKey ).Number ) + EmUnit;
            rules.Add( Rule( ParagraphSelector, CssProperties.MarginTop, Zero, true ) );
            rules.Add( Rule( ParagraphSelector, CssProperties.MarginBottom, after, true ) );
        }

        return new( rule, lineHeight, spacing, none && blankLine, string.Join( " ", rules ) );
    }

    /// <summary>Decides the line height by the exact, minimum and normal settings and adds its rule; the book's own applies where no rule is added.</summary>
    private static ( PrintLineHeightRule Rule, string? LineHeight ) LineHeightOf( PrintProfile profile, PrintAuthorStyle author, List<string> rules )
    {
        var exact = PrintProfiles.Value( profile, ExactLineKey ).Number;
        if ( exact > 0 )
            return Override( PrintLineHeightRule.Exact, Number( exact ) + PointUnit, rules );

        var leading = PrintSettingResolver.Resolve( profile, PrintSettingRegistry.Find( LeadingKey )!, author );
        var minimum = PrintProfiles.Value( profile, MinimumLeadingKey ).Number / PercentPerFactor;
        var raised = leading.Value.Number < minimum;
        if ( leading.Origin == PrintSettingOrigin.Profile )
            return Override( raised ? PrintLineHeightRule.Minimum : PrintLineHeightRule.Normal, Number( Math.Max( leading.Value.Number, minimum ) ), rules );
        if ( raised && PrintProfiles.States( profile, MinimumLeadingKey ) )
            return Override( PrintLineHeightRule.Minimum, Number( minimum ), rules );
        if ( leading.Origin == PrintSettingOrigin.Document )
            return ( PrintLineHeightRule.Book, null );

        var normal = Number( Math.Max( leading.Value.Number, minimum ) );
        rules.Add( Rule( RootSelector, CssProperties.LineHeight, normal, false ) );
        return ( raised ? PrintLineHeightRule.Minimum : PrintLineHeightRule.Normal, normal );
    }

    private static ( PrintLineHeightRule Rule, string? LineHeight ) Override( PrintLineHeightRule rule, string lineHeight, List<string> rules )
    {
        rules.Add( Rule( BodyTextSelector, CssProperties.LineHeight, lineHeight, true ) );
        return ( rule, lineHeight );
    }

    /// <summary>
    /// A property the paragraph inherits: only a value the profile states is declared, as an override of the paragraph.
    /// The defaults (start alignment, no indent) are what the engine does without a declaration, and declaring "left"
    /// would turn a right-to-left book around.
    /// </summary>
    private static void Inherited( PrintProfile profile, PrintAuthorStyle author, string key, string property, Func<PrintSettingValue, string> css, List<string> rules )
    {
        var resolved = PrintSettingResolver.Resolve( profile, PrintSettingRegistry.Find( key )!, author );
        if ( resolved.Origin == PrintSettingOrigin.Profile )
        {
            rules.Add( Rule( ParagraphSelector, property, css( resolved.Value ), true ) );
        }
    }

    /// <summary>A paragraph margin in em: the profile's value overrides, the default yields to every declaration of the book.</summary>
    private static void Margin( PrintProfile profile, PrintAuthorStyle author, string key, string property, List<string> rules )
    {
        var resolved = PrintSettingResolver.Resolve( profile, PrintSettingRegistry.Find( key )!, author );
        if ( resolved.Origin == PrintSettingOrigin.Document )
            return;
        var size = resolved.Value.Number == 0 ? Zero : Number( resolved.Value.Number ) + EmUnit;
        rules.Add( Rule( ParagraphSelector, property, size, resolved.Origin == PrintSettingOrigin.Profile ) );
    }

    private static string Rule( string selector, string property, string value, bool important ) => $"{selector} {{ {property}: {value}{( important ? Important : "" )} }}";

    private static string Number( decimal value ) => value.ToString( "0.####", CultureInfo.InvariantCulture );
}
