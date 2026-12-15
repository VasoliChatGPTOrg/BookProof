using System.Globalization;

namespace Vipl.BookProof.PrintModel;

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
/// element; an element with a line height of its own in the book keeps it, so the author's block structure is not lost,
/// unless it is below a minimum the profile states: <see cref="PrintLineHeightFloor"/> raises it in the book's CSS (#587).</item>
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
    private const string LeadingKey = "leading", MinimumLeadingKey = PrintLineHeightFloor.SettingKey, ExactLineKey = "exactLine", AlignKey = "align", IndentKey = "indent";
    private const string SpaceBeforeKey = "spaceBefore", SpaceAfterKey = "spaceAfter", NoSpacingKey = "noParaSpace", BlankLineKey = "blankLine", BlankLineSizeKey = "blankLineSize";

    /// <summary>
    /// Issue #587 (effective computed preview): the line height of the body text as the inspector shows it, in points for
    /// <see cref="PrintLineHeightRule.Exact"/> and as a factor of the font size otherwise, the book's own included.
    /// </summary>
    public decimal LineHeightAmount { get; private init; }

    /// <summary>Issue #587 (effective computed preview): the size of the blank line in em, which applies while <see cref="Spacing"/> is a blank line.</summary>
    public decimal BlankLineSize { get; private init; }

    /// <summary>The setting that switches on a spacing mode other than the stated space, or null for the stated space.</summary>
    public string? SpacingModeKey => Spacing switch
    {
        PrintParagraphSpacing.None => NoSpacingKey,
        PrintParagraphSpacing.BlankLine => BlankLineKey,
        _ => null
    };

    /// <summary>The settings whose effect on the body text's line height the inspector shows.</summary>
    public static ImmutableArray<string> LineHeightKeys { get; } = [ LeadingKey, MinimumLeadingKey, ExactLineKey ];

    /// <summary>The settings that choose the spacing mode, with the size of the blank line; the others of <see cref="SpacingKeys"/> are the stated space.</summary>
    public static ImmutableArray<string> SpacingModeKeys { get; } = [ NoSpacingKey, BlankLineKey, BlankLineSizeKey ];

    /// <summary>The settings whose effect on the space between paragraphs the inspector shows.</summary>
    public static ImmutableArray<string> SpacingKeys { get; } = [ SpaceBeforeKey, SpaceAfterKey, .. SpacingModeKeys ];

    private const string PointUnit = "pt", PixelUnit = "px", EmUnit = "em", Zero = "0";

    /// <summary>The settings read here, by key.</summary>
    public static ImmutableArray<string> SettingKeys { get; } =
        [ LeadingKey, MinimumLeadingKey, ExactLineKey, AlignKey, IndentKey, SpaceBeforeKey, SpaceAfterKey, NoSpacingKey, BlankLineKey, BlankLineSizeKey ];

    /// <summary>The paragraph style of a profile for a book whose CSS states what <paramref name="author"/> holds.</summary>
    public static PrintParagraphStyle Read( PrintProfile profile, PrintAuthorStyle author )
    {
        ArgumentNullException.ThrowIfNull( profile );
        ArgumentNullException.ThrowIfNull( author );
        var rules = new List<string>();
        var ( rule, lineHeight, amount ) = LineHeightOf( profile, author, rules );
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
            rules.Add( PrintUserCss.Rule( PrintUserCss.Paragraph, CssProperties.MarginTop, Zero, true ) );
            rules.Add( PrintUserCss.Rule( PrintUserCss.Paragraph, CssProperties.MarginBottom, after, true ) );
        }

        return new( rule, lineHeight, spacing, none && blankLine, string.Join( " ", rules ) )
        {
            LineHeightAmount = amount,
            BlankLineSize = PrintProfiles.Value( profile, BlankLineSizeKey ).Number
        };
    }

    /// <summary>
    /// Decides the line height by the exact, minimum and normal settings and adds its rule; the book's own applies where no
    /// rule is added. The amount is in points for an exact line height and a factor of the font size otherwise.
    /// </summary>
    private static ( PrintLineHeightRule Rule, string? LineHeight, decimal Amount ) LineHeightOf( PrintProfile profile, PrintAuthorStyle author, List<string> rules )
    {
        var exact = PrintProfiles.Value( profile, ExactLineKey ).Number;
        if ( exact > 0 )
            return Override( PrintLineHeightRule.Exact, exact, Number( exact ) + PointUnit, rules );

        var leading = PrintUserCss.Resolve( profile, author, LeadingKey );
        var minimum = PrintLineHeightFloor.Minimum( profile );
        var raised = leading.Value.Number < minimum;
        var normal = Math.Max( leading.Value.Number, minimum );
        if ( leading.Origin == PrintSettingOrigin.Profile )
            return Override( raised ? PrintLineHeightRule.Minimum : PrintLineHeightRule.Normal, normal, Number( normal ), rules );
        if ( raised && PrintProfiles.States( profile, MinimumLeadingKey ) )
            return Override( PrintLineHeightRule.Minimum, minimum, Number( minimum ), rules );
        if ( leading.Origin == PrintSettingOrigin.Document )
            return ( PrintLineHeightRule.Book, null, leading.Value.Number );

        rules.Add( PrintUserCss.Rule( PrintUserCss.Root, CssProperties.LineHeight, Number( normal ), false ) );
        return ( raised ? PrintLineHeightRule.Minimum : PrintLineHeightRule.Normal, Number( normal ), normal );
    }

    private static ( PrintLineHeightRule Rule, string? LineHeight, decimal Amount ) Override( PrintLineHeightRule rule, decimal amount, string lineHeight, List<string> rules )
    {
        rules.Add( PrintUserCss.Rule( PrintUserCss.BodyText, CssProperties.LineHeight, lineHeight, true ) );
        return ( rule, lineHeight, amount );
    }

    /// <summary>
    /// A property the paragraph inherits: only a value the profile states is declared, as an override of the paragraph.
    /// The defaults (start alignment, no indent) are what the engine does without a declaration, and declaring "left"
    /// would turn a right-to-left book around.
    /// </summary>
    private static void Inherited( PrintProfile profile, PrintAuthorStyle author, string key, string property, Func<PrintSettingValue, string> css, List<string> rules ) =>
        PrintUserCss.Override( rules, profile, author, key, PrintUserCss.Paragraph, property, css );

    /// <summary>A paragraph margin in em: the profile's value overrides, the default yields to every declaration of the book.</summary>
    private static void Margin( PrintProfile profile, PrintAuthorStyle author, string key, string property, List<string> rules )
    {
        var resolved = PrintUserCss.Resolve( profile, author, key );
        if ( resolved.Origin == PrintSettingOrigin.Document )
            return;
        var size = resolved.Value.Number == 0 ? Zero : Number( resolved.Value.Number ) + EmUnit;
        rules.Add( PrintUserCss.Rule( PrintUserCss.Paragraph, property, size, resolved.Origin == PrintSettingOrigin.Profile ) );
    }

    private static string Number( decimal value ) => value.ToString( "0.####", CultureInfo.InvariantCulture );
}
