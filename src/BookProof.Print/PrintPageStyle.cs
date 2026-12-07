using System.Globalization;
using PeachBrackets;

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

    internal static PrintPageStyle Resolve( PrintProfile profile, PrintAuthorStyle author, ImmutableArray<PrintFinding>.Builder findings )
    {
        var trim = PrintPageSizes.Trim( profile, author );
        var preset = PrintMargins.Preset( profile ) ?? DefaultPreset( profile, findings );
        return new( Points( trim.WidthMicrometers ),
            Points( trim.HeightMicrometers ),
            PrintMargins.ForPage( preset, profile, true ),
            PrintMargins.ForPage( preset, profile, false ),
            PrintProfiles.Value( profile, DocumentMarginsKey ).Flag );
    }

    /// <summary>The default margins, with the finding that the profile states a preset nobody knows.</summary>
    private static PrintMarginPreset DefaultPreset( PrintProfile profile, ImmutableArray<PrintFinding>.Builder findings )
    {
        var stated = PrintProfiles.Value( profile, PrintMargins.SettingKey ).Text;
        findings.Add( new( PrintFindingKind.UnknownMarginPreset, ErrorText.Format( ErrorText.ThePrintMarginPresetIsUnknown, stated, PrintMargins.Default.Id ) ) );
        return PrintMargins.Default;
    }

    /// <summary>The <c>@page</c> rules of the user stylesheet: the engine numbers pages from one, and its odd pages are the right-hand ones.</summary>
    internal string Css
    {
        get
        {
            var importance = DocumentMarginsWin ? "" : " !important";
            return $"@page {{ size: {Number( WidthPoints )}pt {Number( HeightPoints )}pt !important; {Margins( OddPage, importance )} }} "
                + $"@page :right {{ {Margins( OddPage, importance )} }} @page :left {{ {Margins( EvenPage, importance )} }}";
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
