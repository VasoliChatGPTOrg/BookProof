using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Vipl.BookProof.Core;

/// <summary>What one page of a print carries beside its text: its page label, its header and its footer; each is empty where the page has none.</summary>
public readonly record struct PrintRunningPage( string Label, string Header, string Footer );

/// <summary>
/// The labels and running texts of the pages of a print (#459), worked out from the settings and the page count alone,
/// so the layout model, the painted pages and the PDF page labels all state the same.
/// <list type="bullet">
/// <item>The physical page is its position in the output. Its label is the number the profile gives it: none or a
/// lower-case Roman numeral on the leading pages outside the numbering, then decimal numbers from
/// <see cref="PrintRunningSettings.NumberStart"/>.</item>
/// <item>A template is plain text with the tokens <c>{page}</c>, <c>{pages}</c>, <c>{title}</c>, <c>{author}</c> and
/// <c>{section}</c>; nothing in it is run or loaded. <c>{pages}</c> is the last number of the numbering. Any other name
/// in braces stays as written and is listed by <see cref="UnknownTokens"/>.</item>
/// <item>A page without a label carries no header and no footer. A text that is left with nothing but separators once
/// its tokens are filled in is empty.</item>
/// </list>
/// </summary>
public static partial class PrintRunningMatter
{
    public const string PageToken = "{page}", TitleToken = "{title}", SectionToken = "{section}";
    private const string PagesToken = "{pages}", AuthorToken = "{author}";

    /// <summary>The characters a template uses between its parts, which do not stand alone at either end of a text.</summary>
    private const string Separators = " \t·•|/–—-:,";

    private static readonly ImmutableArray<string> Tokens = [ PageToken, PagesToken, TitleToken, AuthorToken, SectionToken ];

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
        return pageIndex >= settings.UnnumberedPages
            ? ( settings.NumberStart + pageIndex - settings.UnnumberedPages ).ToString( CultureInfo.InvariantCulture )
            : settings.RomanFrontMatter ? Roman( pageIndex + 1 ) : "";
    }

    /// <summary>What every page carries.</summary>
    /// <param name="settings">The running matter settings of the profile.</param>
    /// <param name="title">The title of the output.</param>
    /// <param name="author">The author of the output.</param>
    /// <param name="sections">The section each page belongs to, by physical position; a page beyond the list has none.</param>
    /// <param name="pageCount">The count of pages of the output.</param>
    public static ImmutableArray<PrintRunningPage> Pages( PrintRunningSettings settings, string title, string author, IReadOnlyList<string> sections, int pageCount )
    {
        ArgumentNullException.ThrowIfNull( settings );
        ArgumentNullException.ThrowIfNull( sections );
        var labels = Labels( settings, pageCount );
        var last = ( settings.NumberStart + Math.Max( pageCount - settings.UnnumberedPages, 1 ) - 1 ).ToString( CultureInfo.InvariantCulture );
        return [ .. labels.Select( ( label, index ) =>
        {
            return label.Length == 0
                ? new PrintRunningPage( "", "", "" )
                : new( label, Filled( settings.HeaderTemplate ), Filled( settings.FooterTemplate ) );

            string Filled( string template ) => Trimmed( TokenPattern().Replace( template,
                token => token.Value switch
                {
                    PageToken => label,
                    PagesToken => last,
                    TitleToken => title,
                    AuthorToken => author,
                    SectionToken => index < sections.Count ? sections[ index ] : "",
                    _ => token.Value
                } ) );
        } ) ];
    }

    private static string Trimmed( string text ) => text.Trim( Separators.ToCharArray() );

    private static string Roman( int number )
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
