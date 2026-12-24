using System.Globalization;
using PeachBrackets;
using Vipl.BookProof.Print.Localization;

namespace Vipl.BookProof.Print;

/// <summary>
/// The page geometry of a profile for the engine: the trim size, which the book's <c>@page</c> rule may state where the
/// profile leaves it to the document, and the margins of odd and even pages from the profile's margin preset, gutter and
/// binding edge. The margins are the profile's unless its <c>docMargins</c> toggle lets the book's own <c>@page</c>
/// margins decide; then the profile's margins only apply where the book states none.
/// </summary>
internal sealed record PrintPageStyle( double WidthPoints, double HeightPoints, PrintPageMargins OddPage, PrintPageMargins EvenPage, bool DocumentMarginsWin )
{
    private const string DocumentMarginsKey = "docMargins";
    private const double PointsPerInch = 72;

    /// <summary>The paper the profile or the book's <c>@page</c> rule states, which the print names (#427).</summary>
    public required PrintPageSize Paper { get; init; }

    /// <summary>The part of every top margin that a binding along the top takes (#416), where no running text can stand.</summary>
    public long TopGutterMicrometers { get; private init; }

    /// <summary>
    /// How far the background of the page is drawn past its trim (#688, from #596 "actual trim/media/bleed"), in points. It is the
    /// profile's alone, like the trim: a bleed or marks the book's <c>@page</c> rule states are not used.
    /// </summary>
    private double BleedPoints { get; init; }

    /// <summary>The named page of the replacement cover (#593), which always has the profile's margins of a right-hand page.</summary>
    private const string CoverPageName = "bookproof-cover";

    /// <summary>How much lower than the text area the cover page is, so that rounding never pushes its image onto a second page.</summary>
    private const double CoverFitAllowancePoints = 1;

    internal static PrintPageStyle Resolve( PrintProfile profile, PrintAuthorStyle author, ImmutableArray<PrintFinding>.Builder findings )
    {
        var trim = PrintPageSizes.Trim( profile, author );
        var preset = ( PrintMargins.Preset( profile ) ?? DefaultPreset( profile, findings ) ).On( trim.WidthMicrometers, trim.HeightMicrometers );
        return new( Points( trim.WidthMicrometers ),
            Points( trim.HeightMicrometers ),
            WithinTrim( PrintMargins.ForPage( preset, profile, true ), findings ),
            WithinTrim( PrintMargins.ForPage( preset, profile, false ), findings ),
            PrintProfiles.Value( profile, DocumentMarginsKey ).Flag )
        {
            Paper = trim,
            TopGutterMicrometers = PrintMargins.TopGutter( profile ),
            BleedPoints = Points( PrintImpositionSettings.Read( profile ).BleedMicrometers )
        };
    }

    /// <summary>
    /// Issue #416 ("validate positive printable content region, show meaningful warnings, no silent clamping"): an odd/even
    /// shift wider than a side margin would put text past the trim, so that margin prints as zero and a finding says so.
    /// </summary>
    private static PrintPageMargins WithinTrim( PrintPageMargins margins, ImmutableArray<PrintFinding>.Builder findings )
    {
        if ( margins is { Left: >= 0, Right: >= 0 } )
            return margins;

        findings.Add( new( PrintFindingKind.TextAreaOutsideTrim, ErrorText.Format( PrintText.ThePrintPageShiftPassesTheTrim, Points( - Math.Min( margins.Left, margins.Right ) ) ) ) );
        return margins with
        {
            Left = Math.Max( margins.Left, 0 ),
            Right = Math.Max( margins.Right, 0 )
        };
    }

    /// <summary>The default margins, with the finding that the profile states a preset nobody knows.</summary>
    private static PrintMarginPreset DefaultPreset( PrintProfile profile, ImmutableArray<PrintFinding>.Builder findings )
    {
        var stated = PrintProfiles.Value( profile, PrintMargins.SettingKey ).Text;
        findings.Add( new( PrintFindingKind.UnknownMarginPreset, ErrorText.Format( PrintText.ThePrintMarginPresetIsUnknown, stated, PrintMargins.Default.Id ) ) );
        return PrintMargins.Default;
    }

    /// <summary>
    /// The page rules of the user stylesheet. The margins of the page are all the space the print puts around the text (#416:
    /// "exact values"): the eight pixels a browser leaves around the body on a screen are not added to them, and a book that
    /// states a margin of its body keeps it. The engine numbers pages from one, and its odd pages are the right-hand ones.
    /// The replacement cover (#593) is a named page with the profile's right-hand margins whatever the book's <c>@page</c>
    /// rules state, and is as high as its text area, so that its image takes exactly one page.
    /// </summary>
    internal string Css
    {
        get
        {
            var importance = DocumentMarginsWin ? "" : " !important";
            var coverHeight = HeightPoints - Points( OddPage.Top ) - Points( OddPage.Bottom ) - CoverFitAllowancePoints;
            return $"{PrintUserCss.Rule( HtmlTags.Body, CssProperties.Margin, "0", false )} @page {{ size: {Number( WidthPoints )}pt {Number( HeightPoints )}pt !important; bleed: {Number( BleedPoints )}pt !important; marks: none !important; {Margins( OddPage, importance )} }} "
                + $"@page :right {{ {Margins( OddPage, importance )} }} @page :left {{ {Margins( EvenPage, importance )} }} "
                + $"@page {CoverPageName} {{ {Margins( OddPage, " !important" )} }} .{PrintFlow.CoverPageClass} {{ page: {CoverPageName}; height: {Number( coverHeight )}pt }}";
        }
    }

    /// <summary>The sheet and the margins of the first page, which the engine uses where no <c>@page</c> rule states them.</summary>
    internal void Apply( HtmlDocumentOptions options )
    {
        options.PageWidthPoints = WidthPoints;
        options.PageHeightPoints = HeightPoints;
        options.MarginTopPoints = Points( OddPage.Top );
        options.MarginRightPoints = Points( OddPage.Right );
        options.MarginBottomPoints = Points( OddPage.Bottom );
        options.MarginLeftPoints = Points( OddPage.Left );
    }

    private static string Margins( PrintPageMargins margins, string importance ) =>
        $"margin-top: {Number( Points( margins.Top ) )}pt{importance}; margin-right: {Number( Points( margins.Right ) )}pt{importance}; "
        + $"margin-bottom: {Number( Points( margins.Bottom ) )}pt{importance}; margin-left: {Number( Points( margins.Left ) )}pt{importance};";

    internal static double Points( long micrometers ) => micrometers * PointsPerInch / PaperUnits.MicrometersPerInch;

    private static string Number( double value ) => value.ToString( "0.####", CultureInfo.InvariantCulture );
}
