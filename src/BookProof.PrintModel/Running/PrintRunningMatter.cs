using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Vipl.BookProof.PrintModel;

/// <summary>
/// What one page of a print carries beside its text: its page label, its header and its footer; each is empty where the
/// page has none. The label is the logical one the numbering gives; <see cref="Historical"/> is the label of the page of
/// the source edition the page holds, from the book's page-break markers (#590), and the physical position is the index
/// of the page in the output.
/// </summary>
public readonly record struct PrintRunningPage( string Label, string Header, string Footer, string Historical = "" );

/// <summary>
/// What the layout says about one physical page (#590): the section it belongs to with that section's number counted from
/// one (zero for none), whether the section starts on it, whether it is blank (holds no line of text), and the label of
/// the source page it holds. <see cref="Cover"/> marks the cover page that opens the print (#689, from the #593 open point
/// "the running header can still print on the cover page"), which carries no running text under any variant.
/// </summary>
public readonly record struct PrintRunningPageFacts( string Section, int SectionNumber, bool OpensSection, bool Blank, string Historical, bool Cover = false );

/// <summary>
/// The labels and running texts of the pages of a print (#459), worked out from the settings and the page count alone,
/// so the layout model, the painted pages and the PDF page labels all state the same.
/// <list type="bullet">
/// <item>The physical page is its position in the output. Its label is the number the profile gives it: the label of
/// the range of the page map (#590) that covers it, or else none or a lower-case Roman numeral on the leading pages
/// outside the numbering, then decimal numbers from <see cref="PrintRunningSettings.NumberStart"/>.</item>
/// <item>A template is plain text with the tokens <c>{page}</c>, <c>{pages}</c>, <c>{title}</c>, <c>{author}</c>,
/// <c>{section}</c>, <c>{physical}</c> and <c>{historical}</c>; nothing in it is run or loaded. <c>{pages}</c> is the
/// label of the last page numbered in decimal numbers without a prefix, <c>{physical}</c> the position of the page counted from one and
/// <c>{historical}</c> the label of the source page it holds. Any other name in braces stays as written and is listed by
/// <see cref="UnknownTokens"/>.</item>
/// <item>A page takes the template of the most specific variant of the page map that applies to it: blank, first page
/// of a section, a numbered section, odd or even; else the template of the settings. A blank page without a blank
/// variant, a cover page and a page without a label carry no header and no footer. A text that is left with nothing but separators
/// once its tokens are filled in is empty.</item>
/// </list>
/// </summary>
public static partial class PrintRunningMatter
{
    public const string PageToken = "{page}", TitleToken = "{title}", SectionToken = "{section}";
    private const string PagesToken = "{pages}", AuthorToken = "{author}", PhysicalToken = "{physical}", HistoricalToken = "{historical}";

    /// <summary>The characters a template uses between its parts, which do not stand alone at either end of a text.</summary>
    private const string Separators = " \t·•|/–—-:,";

    private static readonly ImmutableArray<string> Tokens = [ PageToken, PagesToken, TitleToken, AuthorToken, SectionToken, PhysicalToken, HistoricalToken ];

    private static readonly ImmutableArray<( int Value, string Numeral )> RomanNumerals =
    [
        ( 1000, "m" ),
        ( 900, "cm" ),
        ( 500, "d" ),
        ( 400, "cd" ),
        ( 100, "c" ),
        ( 90, "xc" ),
        ( 50, "l" ),
        ( 40, "xl" ),
        ( 10, "x" ),
        ( 9, "ix" ),
        ( 5, "v" ),
        ( 4, "iv" ),
        ( 1, "i" )
    ];

    [ GeneratedRegex( @"\{[A-Za-z]+\}" ) ]
    private static partial Regex TokenPattern();

    /// <summary>The names in braces a template holds that are no token, each once, as written.</summary>
    public static ImmutableArray<string> UnknownTokens( string template )
    {
        ArgumentNullException.ThrowIfNull( template );
        return [ .. TokenPattern().Matches( template ).Select( match => match.Value ).Where( token => !Tokens.Contains( token ) ).Distinct( StringComparer.Ordinal ) ];
    }

    /// <summary>The label of every page, by physical position.</summary>
    public static ImmutableArray<string> Labels( PrintRunningSettings settings, int pageCount )
    {
        ArgumentNullException.ThrowIfNull( settings );
        return [ .. Enumerable.Range( 0, pageCount ).Select( index => Label( settings, index ) ) ];
    }

    /// <summary>The label of the page at a zero-based physical position, which depends on nothing but the position, so the printed contents can name it before the page count is known (#589).</summary>
    public static string Label( PrintRunningSettings settings, int pageIndex )
    {
        ArgumentNullException.ThrowIfNull( settings );
        return settings.PageMap.Label( pageIndex ) ?? ( pageIndex >= settings.UnnumberedPages
            ? ( settings.NumberStart + pageIndex - settings.UnnumberedPages ).ToString( CultureInfo.InvariantCulture )
            : settings.RomanFrontMatter ? Roman( pageIndex + 1 ) : "" );
    }

    /// <summary>Whether the page at a zero-based physical position is numbered in decimal numbers without a prefix, which <c>{pages}</c> counts.</summary>
    private static bool CountsInDecimal( PrintRunningSettings settings, int pageIndex ) => settings.PageMap.CountsInDecimal( pageIndex ) ?? pageIndex >= settings.UnnumberedPages;

    /// <summary>What every page carries.</summary>
    /// <param name="settings">The running matter settings of the profile.</param>
    /// <param name="title">The title of the output.</param>
    /// <param name="author">The author of the output.</param>
    /// <param name="sections">The section each page belongs to, by physical position; a page beyond the list has none.</param>
    /// <param name="pageCount">The count of pages of the output.</param>
    public static ImmutableArray<PrintRunningPage> Pages( PrintRunningSettings settings, string title, string author, IReadOnlyList<string> sections, int pageCount )
    {
        ArgumentNullException.ThrowIfNull( sections );
        var facts = new PrintRunningPageFacts[ pageCount ];
        for ( var index = 0; index < pageCount; index ++ )
        {
            var section = index < sections.Count ? sections[ index ] : "";
            var opens = section.Length > 0 && ( index == 0 || sections[ index - 1 ] != section );
            facts[ index ] = new( section, ( index > 0 ? facts[ index - 1 ].SectionNumber : 0 ) + ( opens ? 1 : 0 ), opens, false, "" );
        }

        return Pages( settings, title, author, facts );
    }

    /// <summary>What every page carries, from what the layout says about each page.</summary>
    /// <param name="settings">The running matter settings of the profile.</param>
    /// <param name="title">The title of the output.</param>
    /// <param name="author">The author of the output.</param>
    /// <param name="facts">What the layout says about each page, by physical position.</param>
    public static ImmutableArray<PrintRunningPage> Pages( PrintRunningSettings settings, string title, string author, IReadOnlyList<PrintRunningPageFacts> facts )
    {
        ArgumentNullException.ThrowIfNull( settings );
        ArgumentNullException.ThrowIfNull( facts );
        var labels = Labels( settings, facts.Count );
        var lastDecimal = Enumerable.Range( 0, facts.Count ).LastOrDefault( index => CountsInDecimal( settings, index ), - 1 );
        var last = lastDecimal >= 0 ? labels[ lastDecimal ] : settings.NumberStart.ToString( CultureInfo.InvariantCulture );
        return [ .. labels.Select( ( label, index ) =>
        {
            var page = facts[ index ];
            return label.Length == 0 || page.Cover
                ? new PrintRunningPage( label, "", "", page.Historical )
                : new( label, Filled( Template( true ) ), Filled( Template( false ) ), page.Historical );

            string Template( bool header ) => settings.PageMap.Variant( header, page.Blank, page.OpensSection, page.SectionNumber, index ) is { } variant ? variant.Template
                : page.Blank ? ""
                : header ? settings.HeaderTemplate : settings.FooterTemplate;

            string Filled( string template ) => Trimmed( TokenPattern().Replace( template,
                token => token.Value switch
                {
                    PageToken => label,
                    PagesToken => last,
                    TitleToken => title,
                    AuthorToken => author,
                    SectionToken => page.Section,
                    PhysicalToken => ( index + 1 ).ToString( CultureInfo.InvariantCulture ),
                    HistoricalToken => page.Historical,
                    _ => token.Value
                } ) );
        } ) ];
    }

    private static string Trimmed( string text ) => text.Trim( Separators.ToCharArray() );

    /// <summary>A positive number as a lower-case Roman numeral.</summary>
    internal static string Roman( int number )
    {
        var numeral = new StringBuilder();
        foreach ( var ( value, text ) in RomanNumerals )
        {
            while ( number >= value )
            {
                numeral.Append( text );
                number -= value;
            }
        }

        return numeral.ToString();
    }
}
