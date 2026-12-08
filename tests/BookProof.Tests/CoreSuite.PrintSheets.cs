using System.Globalization;
using PeachDrawing.PDF;
using Vipl.BookProof.Print;

namespace Vipl.BookProof.Tests;

// The sheets of a print (#462, extending #419): which page stands where on which side of which sheet.
internal sealed partial class CoreSuite
{
    private const long PrintA5Width = 148_000, PrintA5Height = 210_000;

    /// <summary>The sides of a plan in print order: sheet number, F or B, the pages from the left (one-based, a dash for a blank) and an R where the side is turned.</summary>
    private static string PrintSides( PrintImpositionPlan plan ) => string.Join( " ",
        plan.Sides.Select( side =>
        $"{side.Sheet + 1}{( side.Back ? "B" : "F" )}[{string.Join( ",", side.Pages.Select( page => page is { } index ? ( index + 1 ).ToString( CultureInfo.InvariantCulture ) : "-" ) )}]{( side.Rotated ? "R" : "" )}" ) );

    private static PrintImpositionPlan PrintPlan( int pages, params ( string Key, object Value )[] settings ) =>
        PrintImpositionPlan.Create( pages, PrintA5Width, PrintA5Height, PrintImpositionSettings.Read( PrintProfileStating( settings ) ) );

    /// <summary>The settings that give every page of the imposition book a footer naming it, "Strana" and its number, so that each page can be found on a sheet.</summary>
    private static readonly ( string Key, object Value )[] PrintNamedFooters = [ ( "footer", "custom" ), ( "footerText", "Strana {page}" ), ( "header", "none" ) ];

    /// <summary>
    /// The four A6 pages the imposed PDF checks of #462 and #597 place on sheets: thirty numbered lines and a last chapter,
    /// every page with its named footer.
    /// </summary>
    private static async Task<PrintOutput> PrintFourNamedPages()
    {
        var lines = Enumerable.Range( 1, 30 ).Select( number => $"<p>Red {number}.</p>" );
        var print = await PrintOnA6( await PrintContentsBook( null, [ "<h1>Glava</h1>" + string.Concat( lines ), "<h1>Kraj</h1><p>Poslednji red.</p>" ] ), PrintProfileStating( PrintNamedFooters ) );
        Check( print.Layout.PageCount == 4, $"The book for imposition does not have four pages: {print.Layout.PageCount}" );
        return print;
    }

    /// <summary>Where a text stands on a page of a PDF, in points: its left and top edges and its width.</summary>
    private static ( double Left, double Top, double Width ) PrintTextBounds( PdfPageSource pdf, int page, string text )
    {
        var content = pdf.GetText( page );
        var bounds = content.GetBounds( content.Text.IndexOf( text, StringComparison.Ordinal ), text.Length );
        return ( bounds.Min( rectangle => rectangle.X ), bounds.Min( rectangle => rectangle.Y ), bounds.Max( rectangle => rectangle.X + rectangle.Width ) - bounds.Min( rectangle => rectangle.X ) );
    }

    /// <summary>Whether a plan places every page of a book of that many pages on exactly one side, and how many places of its sides it leaves blank.</summary>
    private static ( bool PlacedOnce, int Blanks ) PrintPlacement( PrintImpositionPlan plan, int pages ) =>
        ( plan.Sides.SelectMany( side => side.Pages ).OfType<int>().Order().SequenceEqual( Enumerable.Range( 0, pages ) ), plan.Sides.Sum( side => side.Pages.Length ) - pages );

    private async Task PrintSheetChecks()
    {
        // Issue #462 ("Sheet & binding: sheet size/orientation, imposition, duplex, signature, crop marks, bleed/hard
        // margins"; mockup fields sheetPaper, sheetOrientation, imposition, duplex, hardMargin, bleed, creep, cropMarks):
        // the settings are read as typed values in the units of the paper catalog, the sheet in its stated orientation.
        await Test( "The sheet and binding settings of a print profile are read as the imposition, the duplex turn, the oriented sheet and its lengths",
            () =>
            {
                Check( PrintImpositionSettings.Read( PrintProfileStating() ) is
                {
                    Kind: PrintImpositionKind.Sequential, Duplex: PrintSheetDuplex.LongEdge, SheetWidthMicrometers: 297_000, SheetHeightMicrometers: 210_000, HardMarginMicrometers: 3_000,
                    BleedMicrometers: 0, CreepMicrometers: 0, CropMarks: false, PagesAcross: 1, Folds: false
                } && PrintSettingsAreKnown( PrintImpositionSettings.SettingKeys ),
                    "An unstated profile does not read the registry's sheet defaults" );
                Check( PrintImpositionSettings.Read( PrintProfileStating( ( "imposition", "signature-16" ),
                    ( "duplex", "short-edge" ),
                    ( "sheetOrientation", "portrait" ),
                    ( "sheetPaper", "A3" ),
                    ( "creep", 0.5m ),
                    ( "bleed", 3m ),
                    ( "cropMarks", true ) ) ) is
                {
                    Kind: PrintImpositionKind.Signatures, SignaturePages: 16, Duplex: PrintSheetDuplex.ShortEdge, SheetWidthMicrometers: 297_000, SheetHeightMicrometers: 420_000, CreepMicrometers: 500,
                    BleedMicrometers: 3_000, CropMarks: true, PagesAcross: 2, Folds: true
                },
                    "The stated sheet and binding settings were not read" );
                return Task.CompletedTask;
            } );

        // Issue #462 ("standard/user signatures, N-up and saddle stitch", "sheet-side mapping and padding"; "Test
        // permutations, no duplicate/omitted pages") and #419 ("Unit tests for page permutation (no omissions/duplicates
        // except intentional blanks)", "signature remainders"): each imposition places the pages as its binding needs,
        // and every page of the book stands on exactly one side whatever the count of pages.
        await Test( "Sequential, two-up, booklet and signature impositions place every page exactly once, with blanks only where the sheets hold more than the book",
            () =>
            {
                Check( PrintSides( PrintPlan( 3, ( "duplex", "off" ) ) ) == "1F[1] 2F[2] 3F[3]" && PrintSides( PrintPlan( 3 ) ) == "1F[1] 1B[2]R 2F[3] 2B[-]R", "Sequential pages were not placed one to a side" );
                Check( PrintSides( PrintPlan( 5, ( "imposition", "2-up" ), ( "duplex", "off" ) ) ) == "1F[1,2] 2F[3,4] 3F[5,-]" && PrintSides( PrintPlan( 5, ( "imposition", "2-up" ) ) ) == "1F[1,2] 1B[3,4]R 2F[5,-] 2B[-,-]R",
                    "Two-up pages were not placed in reading order: " + PrintSides( PrintPlan( 5, ( "imposition", "2-up" ) ) ) );
                Check( PrintSides( PrintPlan( 8, ( "imposition", "booklet" ) ) ) == "1F[8,1] 1B[2,7]R 2F[6,3] 2B[4,5]R" && PrintSides( PrintPlan( 6, ( "imposition", "booklet" ) ) ) == "1F[-,1] 1B[2,-]R 2F[6,3] 2B[4,5]R",
                    "A booklet was not imposed for saddle stitching, or not padded to four pages a sheet: " + PrintSides( PrintPlan( 6, ( "imposition", "booklet" ) ) ) );

                var signatures = PrintPlan( 38, ( "imposition", "signature-16" ) );
                Check( signatures.SheetCount == 10 && PrintSides( signatures ).StartsWith( "1F[16,1] 1B[2,15]R 2F[14,3]", StringComparison.Ordinal ) && PrintSides( signatures ).Contains( "5F[32,17] 5B[18,31]R", StringComparison.Ordinal )
                       && PrintSides( signatures ).EndsWith( "9F[-,33] 9B[34,-]R 10F[38,35] 10B[36,37]R", StringComparison.Ordinal ),
                    "Signatures of sixteen pages were not imposed one after the other with the remainder last: "
                    + PrintSides( signatures ) );

                string[] impositions = [ "sequential", "2-up", "booklet", "signature-16", "signature-32" ];
                foreach ( var imposition in impositions )
                {
                    for ( var pages = 0; pages <= 70; pages ++ )
                    {
                        var plan = PrintPlan( pages, ( "imposition", imposition ) );
                        var ( placedOnce, blanks ) = PrintPlacement( plan, pages );
                        Check( placedOnce && plan.Sides.Length == plan.SheetCount * 2 && blanks < ( imposition == "sequential" ? 2 : 4 ),
                            $"{imposition} with {pages} pages omits or repeats a page, or pads more than a sheet needs: {PrintSides( plan )}" );
                    }
                }

                return Task.CompletedTask;
            } );

        // Issue #462 ("creep, manual duplex, binding edge", "sheet fit", "actual-size/fit explicit", "Logical vs imposed
        // preview never changes profile") and #419 ("ordering/front-back duplex long/short edge, manual duplex", "no
        // undocumented scaling", "sheet fit/printable bounds"): the back is turned where the sheet is turned over its
        // upper edge; manual duplex prints every front before any back; pages keep their size and are centred, moved
        // towards the fold by the creep of their sheet; a sheet too small, or folded sheets on one side, are problems.
        await Test( "The back of a sheet is turned for the duplex edge, manual duplex prints the fronts first, pages keep their size with creep towards the fold, and a sheet that cannot hold them is a problem",
            () =>
            {
                Check( PrintSides( PrintPlan( 4, ( "imposition", "booklet" ), ( "duplex", "short-edge" ) ) ) == "1F[4,1] 1B[2,3]"
                       && PrintSides( PrintPlan( 4, ( "imposition", "booklet" ), ( "duplex", "short-edge" ), ( "sheetOrientation", "portrait" ) ) ) == "1F[4,1] 1B[2,3]R"
                       && PrintSides( PrintPlan( 2, ( "sheetOrientation", "portrait" ) ) ) == "1F[1] 1B[2]",
                    "The back is not turned exactly where the sheet is turned over its upper edge" );
                Check( PrintSides( PrintPlan( 8, ( "imposition", "booklet" ), ( "duplex", "manual" ) ) ) == "1F[8,1] 2F[6,3] 1B[2,7] 2B[4,5]", "Manual duplex does not print every front before the backs" );

                var plan = PrintPlan( 12, ( "imposition", "booklet" ), ( "creep", 1m ) );
                var places = plan.Sides
                    .Where( side => !side.Back )
                    .Select( side => ( plan.Place( side, 0, PrintA5Width, PrintA5Height ), plan.Place( side, 1, PrintA5Width, PrintA5Height ) ) )
                    .ToArray();
                Check( places.Select( place => place.Item1.LeftMicrometers ).SequenceEqual( [ 500L, 1_000L, 1_500L ] ) && places.Select( place => place.Item2.LeftMicrometers ).SequenceEqual( [ 148_500L, 148_000L, 147_500L ] )
                    && places.All( place => place.Item1.TopMicrometers == 0 ),
                    "The pages are not centred at their size and moved towards the fold by the creep of their sheet: " + string.Join( "; ", places ) );
                Check( plan.Problems.SequenceEqual( [ PrintImpositionProblem.PagesDoNotFitSheet ] ) && PrintPlan( 12, ( "imposition", "booklet" ), ( "hardMargin", 0m ) ).Problems.IsEmpty
                    && PrintPlan( 12, ( "imposition", "booklet" ), ( "hardMargin", 0m ), ( "bleed", 1m ) ).Problems.SequenceEqual( [ PrintImpositionProblem.PagesDoNotFitSheet ] )
                    && PrintPlan( 12, ( "imposition", "booklet" ), ( "sheetPaper", "A3" ), ( "duplex", "off" ) ).Problems.SequenceEqual( [ PrintImpositionProblem.FoldedSheetsNeedBothSides ] )
                    && PrintPlan( 12, ( "sheetPaper", "A3" ) ).Problems.IsEmpty,
                    "A sheet that cannot hold the pages at their size, or folded sheets printed on one side, were not problems" );
                return Task.CompletedTask;
            } );

        // Issue #462 ("Logical vs imposed preview never changes profile", "Test ... no duplicate/omitted pages, sheet fit
        // ... actual print/PDF", "actual-size/fit explicit") and #419 ("Export imposed PDF ... keep normal sequential PDF
        // option independent", "no undocumented scaling", "trim box and exact dimensions"): the imposed PDF has one page
        // for each side of each sheet at the size of the sheet, every page of the book drawn once, at its own size, on
        // the half the plan gives it, the back turned where the plan turns it; a plan with a problem gives no PDF; the
        // print it was made from is not changed.
        await Test( "An imposed PDF holds one sheet side per page with every book page drawn once at its own size on the half its plan gives it, and a plan with a problem gives no PDF",
            async () =>
            {
                var running = PrintNamedFooters;
                var print = await PrintFourNamedPages();
                var printed = print.Pdf.ToArray();

                var booklet = await PrintImposer.ImposeAsync( print, PrintProfileStating( [ .. running, ( "imposition", "booklet" ) ] ) );
                var sheets = PdfPageSource.Open( [ .. booklet.Pdf ] );
                const double a4Long = 297 * 72 / 25.4, a4Short = 210 * 72 / 25.4, half = a4Long / 2;
                Check( PrintSides( booklet.Plan ) == "1F[4,1] 1B[2,3]R" && Math.Abs( sheets.GetPageSize( 0 ).Width - a4Long ) < PrintMeasureTolerance && Math.Abs( sheets.GetPageSize( 1 ).Height - a4Short ) < PrintMeasureTolerance,
                    "The booklet is not one landscape A4 sheet with two sides: " + PrintSides( booklet.Plan ) + " on " + sheets.GetPageSize( 0 ) );
                Check( PrintTextBounds( sheets, 0, "Strana 4" ).Left < half && PrintTextBounds( sheets, 0, "Strana 1" ).Left > half && PrintTextBounds( sheets, 1, "Strana 2" ).Left > half && PrintTextBounds( sheets, 1, "Strana 3" ).Left < half,
                    "The pages are not on the halves the plan gives them, the back turned" );

                var original = PdfPageSource.Open( printed );
                Check( Math.Abs( PrintTextBounds( sheets, 0, "Strana 1" ).Width - PrintTextBounds( original, 0, "Strana 1" ).Width ) < 0.01 && Math.Abs( PrintTextBounds( sheets, 1, "Red 20." ).Width - PrintTextBounds( original, 1, "Red 20." ).Width ) < 0.01,
                    "A page was scaled on its sheet" );
                var all = sheets.GetText( 0 ).Text + "\n" + sheets.GetText( 1 ).Text + "\n";
                Check( Enumerable.Range( 1, 30 ).All( number => all.Split( $"Red {number}.\n" ).Length == 2 ) && all.Split( "Poslednji red." ).Length == 2 && all.Split( "Strana " ).Length == 5,
                    "A page of the book is missing from the sheets or drawn twice" );

                var flat = await PrintImposer.ImposeAsync( print, PrintProfileStating( [ .. running, ( "imposition", "2-up" ), ( "duplex", "off" ), ( "cropMarks", true ) ] ) );
                var unmarked = await PrintImposer.ImposeAsync( print, PrintProfileStating( [ .. running, ( "imposition", "2-up" ), ( "duplex", "off" ) ] ) );
                var flatSheets = PdfPageSource.Open( [ .. flat.Pdf ] );
                Check( PrintSides( flat.Plan ) == "1F[1,2] 2F[3,4]" && PrintTextBounds( flatSheets, 0, "Strana 1" ).Left < half && PrintTextBounds( flatSheets, 0, "Strana 2" ).Left > half && PrintTextBounds( flatSheets, 1, "Strana 4" ).Left > half
                       && !flat.Pdf.SequenceEqual( unmarked.Pdf ) && flatSheets.GetText( 0 ).Text == PdfPageSource.Open( [ .. unmarked.Pdf ] ).GetText( 0 ).Text,
                    "Two-up sheets do not hold the pages in reading order, or crop marks changed more than the marks" );

                var small = await PrintImposer.ImposeAsync( print, PrintProfileStating( [ .. running, ( "imposition", "booklet" ), ( "sheetPaper", "A5" ) ] ) );
                Check( small.Pdf.IsEmpty && small.Plan.Problems.SequenceEqual( [ PrintImpositionProblem.PagesDoNotFitSheet ] ), "A sheet too small for the pages still gave a PDF" );
                Check( booklet.Pdf.SequenceEqual( ( await PrintImposer.ImposeAsync( print, PrintProfileStating( [ .. running, ( "imposition", "booklet" ) ] ) ) ).Pdf ) && print.Pdf.SequenceEqual( printed ),
                    "The same print did not give the same sheets, or imposing changed the print" );
            } );
    }
}
