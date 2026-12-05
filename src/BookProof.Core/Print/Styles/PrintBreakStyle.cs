using System.Globalization;

namespace Vipl.BookProof.Core;

/// <summary>
/// The line and page breaking settings of a print profile as CSS for the print engine (#449): hyphenation, breaking long
/// words, widow and orphan lines, keeping headings with what follows, keeping paragraphs together and linearizing layout
/// tables. Nothing here changes the text: hyphens, breaks and the table layout exist only on the laid-out page.
/// <list type="bullet">
/// <item>Hyphenation the profile switches on is automatic, by the language of the text; switched off, only the soft
/// hyphens the text itself holds break a word. Where the profile states nothing the book's CSS decides, and without
/// either words are not hyphenated automatically.</item>
/// <item>Breaking long words lets a word that is wider than its line break anywhere instead of running over the edge.</item>
/// <item>Widow and orphan counts the profile states override the book for the body and the paragraph element; unstated,
/// the book's or the CSS initial value of two lines applies.</item>
/// <item>Keeping headings with the next block is what the engine does by itself, so the default declares nothing and a
/// book's own break declaration on a heading applies. Stated on, it overrides the book. Stated off, it takes the
/// engine's keep away with a normal declaration, which a keep the book itself states still wins over.</item>
/// <item>Keeping paragraphs together asks for no page break inside a paragraph. The engine breaks a paragraph that is
/// taller than a page anyway, so the layout always ends.</item>
/// <item>Linearizing covers layout tables only: a table whose <c>role</c> is <c>presentation</c> or <c>none</c> is laid
/// out as blocks, one cell under the other. A table without that role is a data table and is never flattened.</item>
/// </list>
/// </summary>
public sealed record PrintBreakStyle( bool Hyphenates, bool HyphenationFromBook, string Css )
{
    private const string HyphenationKey = "hyphenation", LongWordsKey = "longWords", WidowsKey = "widows", OrphansKey = "orphans";
    private const string KeepNextKey = "keepNext", KeepTogetherKey = "keepTogether", LinearizeTablesKey = "linearizeTables";

    private const string OverflowWrap = "overflow-wrap", BreakWord = "break-word", Block = "block", Width = "width";

    /// <summary>The headings a print keeps with the block that follows them.</summary>
    private const string Headings = "h1, h2, h3, h4, h5, h6";

    /// <summary>The parts of a table, below the table element, that a linearized layout table lays out as blocks: its row groups, rows and cells.</summary>
    private static readonly ImmutableArray<string> TableParts =
    [
        "", " > caption", " > thead", " > tbody", " > tfoot", " > tr", " > thead > tr", " > tbody > tr", " > tfoot > tr",
        " > tr > td", " > tr > th", " > thead > tr > td", " > thead > tr > th", " > tbody > tr > td", " > tbody > tr > th", " > tfoot > tr > td", " > tfoot > tr > th"
    ];

    /// <summary>The settings read here, by key.</summary>
    public static ImmutableArray<string> SettingKeys { get; } = [ HyphenationKey, LongWordsKey, WidowsKey, OrphansKey, KeepNextKey, KeepTogetherKey, LinearizeTablesKey ];

    /// <summary>The selector of every part of a layout table, each stated by its path from the table so that a data table nested in a cell is not matched.</summary>
    public static string LayoutTableSelector { get; } = string.Join( ", ",
        HtmlGrammar.PresentationRoles.SelectMany( role => TableParts.Select( part => $"{HtmlTags.Table}[{MarkupAttributes.Role}=\"{role}\"]{part}" ) ) );

    /// <summary>The breaking style of a profile for a book whose CSS states what <paramref name="author"/> holds.</summary>
    public static PrintBreakStyle Read( PrintProfile profile, PrintAuthorStyle author )
    {
        ArgumentNullException.ThrowIfNull( profile );
        ArgumentNullException.ThrowIfNull( author );
        var rules = new List<string>();
        var hyphenation = PrintUserCss.Resolve( profile, author, HyphenationKey );
        if ( hyphenation.Origin == PrintSettingOrigin.Profile )
        {
            rules.Add( PrintUserCss.Rule( PrintUserCss.BodyText, CssProperties.Hyphens, hyphenation.Value.Flag ? CssHyphens.Auto : CssHyphens.Manual, true ) );
        }

        if ( PrintProfiles.Value( profile, LongWordsKey ).Flag )
        {
            rules.Add( PrintUserCss.Rule( PrintUserCss.BodyText, OverflowWrap, BreakWord, true ) );
        }

        Lines( profile, author, WidowsKey, CssProperties.Widows, rules );
        Lines( profile, author, OrphansKey, CssProperties.Orphans, rules );
        if ( PrintProfiles.States( profile, KeepNextKey ) )
        {
            var keeps = PrintProfiles.Value( profile, KeepNextKey ).Flag;
            rules.Add( PrintUserCss.Rule( Headings, CssProperties.BreakAfter, keeps ? CssVocabulary.Avoid : CssVocabulary.Auto, keeps ) );
        }

        if ( PrintProfiles.Value( profile, KeepTogetherKey ).Flag )
        {
            rules.Add( PrintUserCss.Rule( PrintUserCss.Paragraph, CssProperties.BreakInside, CssVocabulary.Avoid, true ) );
        }

        if ( PrintProfiles.Value( profile, LinearizeTablesKey ).Flag )
        {
            rules.Add( PrintUserCss.Rule( LayoutTableSelector, CssProperties.Display, Block, true ) );
            rules.Add( PrintUserCss.Rule( LayoutTableSelector, Width, CssVocabulary.Auto, true ) );
        }

        return new( hyphenation.Value.Flag, hyphenation.Origin == PrintSettingOrigin.Document, string.Join( " ", rules ) );
    }

    /// <summary>A line count the profile states, as an override of the body text.</summary>
    private static void Lines( PrintProfile profile, PrintAuthorStyle author, string key, string property, List<string> rules ) =>
        PrintUserCss.Override( rules, profile, author, key, PrintUserCss.BodyText, property, static value => value.Number.ToString( CultureInfo.InvariantCulture ) );
}
