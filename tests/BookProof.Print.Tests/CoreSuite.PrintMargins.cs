using Vipl.BookProof.Print;
using Vipl.BookProof.Print.Localization;
using Xunit;

namespace Vipl.BookProof.Tests;
// The margins of a print (#416) as the engine lays the pages out.
public sealed partial class CoreSuite
{
    // Issue #416 ("exact values", "Normal (1 in each)", "zero/borderless"): the lines of the text run exactly from margin to
    // margin, borderless ones included. Until this test every book that states no margin of its body was printed with the
    // eight pixels a browser leaves around the body on a screen, 2.1 mm inside the stated margins, inside the guides of the
    // preview and beside the header. A margin the book's own CSS gives its body belongs to the book and still adds to them.
    [ Theory( DisplayName = "The lines of a print run exactly between the stated margins, and only a body margin the book states moves them further in" ) ]
    [ InlineData( "borderless", "", 0 ) ]
    [ InlineData( "narrow", "", 36 ) ]
    [ InlineData( "narrow", "body { margin: 0 10pt }", 46 ) ]
    public async Task PrintsExactMargins( string margin, string bodyCss, double edge )
    {
        var print = await PrintExactMargins( margin, bodyCss );
        Assert.Equal( edge, TextLeft( print, 0 ), PrintMeasureTolerance );
        Assert.Equal( 105 * 72 / 25.4 - edge, print.Layout.Pages[ 0 ].TextRuns.Max( run => run.Bounds.Left + run.Bounds.Width ), PrintMeasureTolerance );
        if ( bodyCss.Length == 0 )
        {
            Assert.Equal( PrintPagesText( ( await PrintExactMargins( margin, "body { margin: 0 }" ) ).Layout ), PrintPagesText( print.Layout ) );
        }
    }

    // Issue #416 ("Include proportional/classical book design presets only with documented formula", "recto/verso parity"):
    // the printed text of a right-hand and of a left-hand page starts exactly where the ninths of an A6 page put it, and no
    // page reaches below them.
    [ Fact( DisplayName = "A print with the classical ninths starts the text of right-hand and left-hand pages at the ninths of the page" ) ]
    public async Task PrintsClassicalMargins()
    {
        var ( book, _ ) = await RunningBookAsync();
        var print = await PrintOnA6( book, PrintProfileStating( ( "margin", "classical-ninths" ), ( "gutter", 0m ) ) );
        const double width = 105 * 72 / 25.4, height = 148 * 72 / 25.4;
        Assert.Equal( width / 9, TextLeft( print, 0 ), PrintMeasureTolerance );
        Assert.Equal( 2 * width / 9, TextLeft( print, 1 ), PrintMeasureTolerance );
        Assert.All( print.Layout.Pages,
            page => Assert.InRange( page.TextRuns.Max( run => run.Bounds.Top + run.Bounds.Height ), 0, height - 2 * height / 9 + PrintMeasureTolerance ) );
        Assert.Empty( print.Layout.Findings );
    }

    // Issue #416 ("gutter value/position", "header/footer offsets", "show meaningful warnings"): with the gutter along the
    // top the text and the header above it stand lower by the gutter on every page and no closer to a side. The bound strip
    // is no room for a header: one that would only fit there is left out and reported, as in a margin without room (#459).
    [ Fact( DisplayName = "A gutter along the top moves the text and its header down on every page, and a header that would stand in the bound strip is reported and not printed" ) ]
    public async Task PrintsTopGutter()
    {
        var ( book, title ) = await RunningBookAsync();
        var plain = await Print( "metric-20", 0m );
        var bound = await Print( "metric-20", 10m );
        const double tenMillimeters = 10 * 72 / 25.4;
        foreach ( var page in new[] { 0, 1 } )
        {
            Assert.Equal( TextTop( plain, page ) + tenMillimeters, TextTop( bound, page ), PrintMeasureTolerance );
            Assert.Equal( RunningLine( plain, title, page ).Top + tenMillimeters, RunningLine( bound, title, page ).Top, PrintMeasureTolerance );
            Assert.Equal( TextLeft( plain, page ), TextLeft( bound, page ), PrintMeasureTolerance );
        }

        var crowded = await Print( "metric-5", 10m );
        Assert.Equal( [ ( PrintFindingKind.RunningTextDoesNotFit, PrintText.PrintRunningTextDoesNotFit ) ], crowded.Layout.Findings.Select( finding => ( finding.Kind, finding.Message ) ) );
        Assert.All( crowded.Layout.Pages, page => Assert.Equal( "", page.Running.Header ) );
        return;

        Task<PrintOutput> Print( string margin, decimal gutter ) =>
            PrintOnA6( book, PrintProfileStating( ( "margin", margin ), ( "gutter", gutter ), ( "gutterPosition", "top" ), ( "footer", "none" ) ) );
    }

    // Issue #444 (an explicit print setting, then the book's own CSS, then the default) for the margins of #416, and Calibre's
    // "use document margins" (docMargins; audited in #427): the profile's margins are those of every page, whatever the book
    // states for all or for single pages and however important it makes that; once the margins are left to the book, its own
    // apply wherever it states them, also with nothing but the plain @page rule every book converted by Calibre has, and the
    // profile's everywhere else. The engine used to let every page rule of the book that has a selector win in the first
    // case, and none without one in the second.
    [ Theory( DisplayName = "The margins of the profile hold against every page rule of the book, and the book's own apply wherever it states them once they are left to it" ) ]
    [ InlineData( false, "@page { margin: 5mm }", "20 20 | 20 20" ) ]
    [ InlineData( false, "@page :first { margin: 10mm } @page :left { margin: 11mm !important } @page wide { margin: 12mm } p { page: wide }", "20 20 | 20 20" ) ]
    [ InlineData( true, "@page :first { margin: 10mm } @page :left { margin: 11mm !important } @page wide { margin: 12mm } p { page: wide }", "12 12 | 11 11" ) ]
    [ InlineData( true, "@page { margin: 5mm 10mm }", "10 5 | 10 5" ) ]
    [ InlineData( true, "@page { margin-top: 30mm }", "20 30 | 20 30" ) ]
    [ InlineData( true, "@page :first { margin-left: 10mm }", "10 20 | 20 20" ) ]
    [ InlineData( true, "", "20 20 | 20 20" ) ]
    public async Task PrintsMarginsByPrecedence( bool documentMargins, string pageCss, string margins )
    {
        const double pointsPerMillimeter = 72 / 25.4;
        var plain = await Print( "" );
        var print = await Print( pageCss );
        Assert.Equal( margins,
            string.Join( " | ",
                new[] { 0, 1 }.Select( page => FormattableString.Invariant(
                    $"{Math.Round( TextLeft( print, page ) / pointsPerMillimeter, 1 )} {Math.Round( 20 + ( TextTop( print, page ) - TextTop( plain, page ) ) / pointsPerMillimeter, 1 )}" ) ) ) );
        return;

        async Task<PrintOutput> Print( string css )
        {
            var book = await PrintBodyBook( "p { margin: 0; text-indent: 0; text-align: left }" + css, "", string.Concat( Enumerable.Repeat( "<p>Red</p>", 90 ) ) );
            return await PrintOnA6( book, PrintProfileStating( ( "margin", "metric-20" ), ( "gutter", 0m ), ( "docMargins", documentMargins ) ) );
        }
    }

    // Issue #688, from #591 ("actual rendered CSS page-margin guides rather than profile-only approximations"): the guides of a print are those of
    // the margins its pages were laid out with. While the profile's margins hold they are the profile's to the micrometer; once the margins are left
    // to the book, each page has the ones the book states for it, and what is wrong with those is said of that page.
    [ Fact( DisplayName = "The margin guides of a page are where its text was laid out, also where the book states the margins" ) ]
    public async Task GuidesFollowTheLayout()
    {
        const string pageCss = "@page { margin: 10mm 12mm 14mm 16mm } @page :left { margin-left: 1mm }";
        var book = await PrintBodyBook( pageCss, "", string.Concat( Enumerable.Repeat( "<p>Red</p>", 90 ) ) );
        var own = await Guides( book, true );
        Assert.Equal( new PrintBox( 16_000, 10_000, 77_000, 124_000 ), own[ 0 ].Text );
        Assert.Empty( own[ 0 ].Problems );
        Assert.Equal( new PrintBox( 1_000, 10_000, 92_000, 124_000 ), own[ 1 ].Text );
        Assert.Equal( [ PrintGuideProblem.TextAreaInPrinterMargin ], own[ 1 ].Problems );

        var profile = await Guides( book, false );
        Assert.Equal( [ PrintPreviewGuides.ForPage( Profile( false ), 0, 105_000, 148_000 ).Text, PrintPreviewGuides.ForPage( Profile( false ), 1, 105_000, 148_000 ).Text ],
            profile.Select( page => page.Text ) );
        Assert.NotEqual( profile[ 0 ].Text, profile[ 1 ].Text );
        return;

        static PrintProfile Profile( bool documentMargins ) =>
            PrintProfileStating( ( "paper", "A6" ), ( "orientation", "portrait" ), ( "docMargins", documentMargins ), ( "hardMargin", 3m ) );

        static async Task<PrintPageGuides[]> Guides( Book book, bool documentMargins )
        {
            var print = await PrintEngine.RenderAsync( BookSnapshot.Capture( book, ct: TestContext.Current.CancellationToken ), Profile( documentMargins ), TestContext.Current.CancellationToken );
            Assert.Equal( print.PageCount, print.TextAreas.Length );
            return [ .. new[] { 0, 1 }.Select( page => PrintPreviewGuides.ForPage( print, Profile( documentMargins ), page ) ) ];
        }
    }

    /// <summary>A6 pages of a book with a line at the left margin and one at the right margin, and no binding gutter.</summary>
    private static async Task<PrintOutput> PrintExactMargins( string margin, string bodyCss )
    {
        var book = await PrintBodyBook( "p { margin: 0; text-indent: 0; text-align: left } p.end { text-align: right }" + bodyCss, "", "<p>Levo</p><p class='end'>Desno</p>" );
        return await PrintOnA6( book, PrintProfileStating( ( "margin", margin ), ( "gutter", 0m ), ( "sourceCss", true ) ) );
    }

    private static double TextLeft( PrintOutput print, int page ) => print.Layout.Pages[ page ].TextRuns.Min( run => run.Bounds.Left );

    private static double TextTop( PrintOutput print, int page ) => print.Layout.Pages[ page ].TextRuns.Min( run => run.Bounds.Top );
}
