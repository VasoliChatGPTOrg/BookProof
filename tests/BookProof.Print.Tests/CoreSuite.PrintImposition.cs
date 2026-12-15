using PeachDrawing.PDF;
using Vipl.BookProof.Print;

namespace Vipl.BookProof.Tests;

// Advanced imposition, binding and printer calibration (#597, the follow-up of #462 and #419): grids of pages, custom
// signatures, right-edge binding, bleed beyond the trim, fold marks, printer offsets and the finishing simulation that
// stands in for a real printer.
internal sealed partial class CoreSuite
{
    /// <summary>The impositions #597 checks for permutations, as profile settings: every kind, several grids and custom signatures.</summary>
    private static readonly ( string Key, object Value )[][] PrintImpositionVariants =
    [
        [ ( "imposition", "sequential" ) ],
        [ ( "imposition", "2-up" ) ],
        [ ( "imposition", "n-up" ) ],
        [ ( "imposition", "n-up" ), ( "gridColumns", 3m ), ( "gridRows", 1m ) ],
        [ ( "imposition", "n-up" ), ( "gridColumns", 2m ), ( "gridRows", 3m ) ],
        [ ( "imposition", "booklet" ) ],
        [ ( "imposition", "signature-16" ) ],
        [ ( "imposition", "signature-32" ) ],
        [ ( "imposition", "signature-custom" ), ( "signaturePages", 4m ) ],
        [ ( "imposition", "signature-custom" ) ],
        [ ( "imposition", "signature-custom" ), ( "signaturePages", 20m ) ]
    ];

    /// <summary>Every imposition variant with every stated press and both binding edges, for each count of pages up to the last: its name, its count of pages and its plan.</summary>
    private static IEnumerable<( string Name, int Pages, PrintImpositionPlan Plan )> PrintImpositionPermutations( int lastPageCount, params ( string Key, object Value )[][] presses )
    {
        foreach ( var variant in PrintImpositionVariants )
        {
            foreach ( var press in presses )
            {
                foreach ( var binding in ( string[] ) [ "left", "right" ] )
                {
                    ( string Key, object Value )[] settings = [ .. variant, .. press, ( "binding", binding ) ];
                    for ( var pages = 0; pages <= lastPageCount; pages ++ )
                    {
                        yield return ( string.Join( ", ", settings ), pages, PrintPlan( pages, settings ) );
                    }
                }
            }
        }
    }

    /// <summary>The trim of a page as the printer puts it on the sheet: the side by its place in printing order, the page by its position on the side.</summary>
    private static PrintBox PrintedTrim( PrintImpositionPlan plan, int side, int position ) =>
        plan.AsPrinted( plan.Sides[ side ], plan.Trim( plan.Sides[ side ], position, PrintA5Width, PrintA5Height ) );

    private static long PrintMisregistration( PrintSimulatedPrinter printer, params ( string Key, object Value )[] settings ) =>
        PrintFinishing.Simulate( PrintPlan( 8, settings ), PrintA5Width, PrintA5Height, printer ).MisregistrationMicrometers;

    private static ImmutableArray<PrintImpositionProblem> PrintProblems( params ( string Key, object Value )[] settings ) => PrintPlan( 8, settings ).Problems;

    /// <summary>The imposed print of the named pages with the stated settings, and its PDF opened for reading.</summary>
    private static async Task<( ImposedPrint Imposed, PdfPageSource Sheets )> PrintImposed( PrintOutput print, params ( string Key, object Value )[] settings )
    {
        var imposed = await PrintImposer.ImposeAsync( print, PrintProfileStating( [ .. PrintNamedFooters, .. settings ] ) );
        return ( imposed, PdfPageSource.Open( [ .. imposed.Pdf ] ) );
    }

    private async Task PrintImpositionChecks()
    {
        // Issue #597 ("user-defined signatures, N-up beyond two", "right-to-left binding", "offsets/calibration",
        // "Verify permutations, no lost/duplicate pages") with #462 ("standard/user signatures, N-up", "binding edge and
        // printer offsets", "Test permutations, no duplicate/omitted pages", "right binding") and #419 ("Unit tests for
        // page permutation (no omissions/duplicates except intentional blanks)", "signature remainders"): the new settings
        // are read as typed values, the binding edge being the profile's own (`binding`, which also places the margins);
        // grids fill each side row by row, custom signatures follow each other with the remainder last, a book bound on its
        // right edge has the mirror image of each side, and every page stands on exactly one side for every imposition,
        // binding edge and count of pages.
        await Test( "Grids, custom signatures, right-edge binding and printer offsets are read from the profile and place every page exactly once, with blanks only where the sheets hold more than the book",
            () =>
            {
                Check( PrintImpositionSettings.Read( PrintProfileStating( ( "imposition", "n-up" ), ( "gridColumns", 3m ), ( "gridRows", 2m ), ( "binding", "right" ) ) ) is
                {
                    Kind: PrintImpositionKind.Grid, PagesAcross: 3, PagesDown: 2, PagesPerSide: 6, BoundRight: true, Folds: false, GutterMicrometers: 0
                } && PrintImpositionSettings.Read( PrintProfileStating( ( "gridColumns", 3m ) ) ) is { Kind: PrintImpositionKind.Sequential, PagesAcross: 1, PagesDown: 1 },
                    "A grid was not read with its columns and rows, or a grid size changed another imposition" );
                Check( PrintImpositionSettings.Read( PrintProfileStating( ( "imposition", "signature-custom" ), ( "signaturePages", 12m ) ) ) is { Kind: PrintImpositionKind.Signatures, SignaturePages: 12 }
                       && PrintImpositionSettings.Read( PrintProfileStating( ( "imposition", "signature-custom" ) ) ).SignaturePages == 8,
                    "A custom signature was not read with its stated or default count of pages" );
                Check( PrintImpositionSettings.Read( PrintProfileStating( ( "frontOffsetX", 1.5m ), ( "frontOffsetY", - 0.5m ), ( "backOffsetX", - 1.2m ), ( "backOffsetY", 0.8m ), ( "bleed", 3m ) ) ) is
                {
                    Offsets: { FrontX: 1_500, FrontY: - 500, BackX: - 1_200, BackY: 800, Largest: ( 1_500, 800 ) }, GutterMicrometers: 6_000
                } && PrintSettingsAreKnown( PrintImpositionSettings.SettingKeys ),
                    "The printer offsets were not read in micrometres, or an unfolded sheet does not keep the bleed of both pages between them" );

                Check( PrintSides( PrintPlan( 9, ( "imposition", "n-up" ) ) ) == "1F[1,2,3,4] 1B[5,6,7,8]R 2F[9,-,-,-] 2B[-,-,-,-]R"
                       && PrintSides( PrintPlan( 9, ( "imposition", "n-up" ), ( "binding", "right" ) ) ) == "1F[2,1,4,3] 1B[6,5,8,7]R 2F[-,9,-,-] 2B[-,-,-,-]R",
                    "A grid does not fill its sides row by row, or a right-bound grid is not read from the right: " + PrintSides( PrintPlan( 9, ( "imposition", "n-up" ), ( "binding", "right" ) ) ) );
                Check( PrintSides( PrintPlan( 8, ( "imposition", "booklet" ), ( "binding", "right" ) ) ) == "1F[1,8] 1B[7,2]R 2F[3,6] 2B[5,4]R",
                    "A right-bound booklet is not the mirror image of a left-bound one" );

                var custom = PrintPlan( 20, ( "imposition", "signature-custom" ), ( "signaturePages", 12m ), ( "sheetPaper", "A3" ) );
                Check( PrintSides( custom ) == "1F[12,1] 1B[2,11]R 2F[10,3] 2B[4,9]R 3F[8,5] 3B[6,7]R 4F[20,13] 4B[14,19]R 5F[18,15] 5B[16,17]R"
                       && custom.Sides.Select( side => side.Signature ).SequenceEqual( [ 0, 0, 0, 0, 0, 0, 1, 1, 1, 1 ] ) && custom.Problems.IsEmpty,
                    "Signatures of twelve pages were not imposed one after the other with the remainder last: " + PrintSides( custom ) );

                foreach ( var ( name, pages, plan ) in PrintImpositionPermutations( 70, [ [] ] ) )
                {
                    var ( placedOnce, blanks ) = PrintPlacement( plan, pages );
                    Check( placedOnce && plan.Sides.All( side => side.Pages.Length == plan.Settings.PagesPerSide ) && blanks < Math.Max( 2 * plan.Settings.PagesPerSide, 4 ),
                        $"{name} with {pages} pages omits or repeats a page, or pads more than a sheet needs: {PrintSides( plan )}" );
                }

                return Task.CompletedTask;
            } );

        // Issue #597 ("real printer or documented simulation", "duplex edges", "right-to-left binding") with #462
        // ("manual duplex, binding edge", "actual print") and #419 ("ordering/front-back duplex long/short edge, manual
        // duplex"): no real printer is available, so PrintFinishing prints each plan on simulated sheets, turns them as the
        // duplex edge says, folds, nests or reads them and reads the book back from the geometry alone. Every imposition,
        // duplex edge, sheet orientation and binding edge reads every page once, in order and upright; a plan with a back
        // not turned, two pages exchanged or backs fed out of order is caught, so the simulation is not a restatement of the plan.
        await Test( "The finishing simulation reads every imposed book in order and upright for every duplex edge, sheet orientation and binding edge, and catches a wrong plan",
            () =>
            {
                ( string Key, object Value )[][] presses =
                [
                    [ ( "duplex", "long-edge" ), ( "sheetOrientation", "landscape" ) ],
                    [ ( "duplex", "long-edge" ), ( "sheetOrientation", "portrait" ) ],
                    [ ( "duplex", "short-edge" ), ( "sheetOrientation", "landscape" ) ],
                    [ ( "duplex", "short-edge" ), ( "sheetOrientation", "portrait" ) ],
                    [ ( "duplex", "manual" ), ( "sheetOrientation", "landscape" ) ],
                    [ ( "duplex", "off" ), ( "sheetOrientation", "portrait" ) ]
                ];
                foreach ( var ( name, pages, plan ) in PrintImpositionPermutations( 40, presses ) )
                {
                    if ( plan.Problems.Contains( PrintImpositionProblem.FoldedSheetsNeedBothSides ) )
                        continue;

                    var book = PrintFinishing.Simulate( plan, PrintA5Width, PrintA5Height );
                    Check( book.Order.SequenceEqual( Enumerable.Range( 0, pages ) ) && book is { Upright: true, FedInOrder: true, MisregistrationMicrometers: 0 },
                        $"{name} with {pages} pages does not finish as a book read in order and upright: "
                        + string.Join( ",", book.Pages.Select( page => page.Page is { } index ? index + 1 + ( page.Upright ? "" : "↓" ) : "-" ) ) );
                }

                var booklet = PrintPlan( 8, ( "imposition", "booklet" ) );
                var unturned = booklet with
                {
                    Sides = [ .. booklet.Sides.Select( side => side.Back ? side with
                {
                    Rotated = !side.Rotated
                } : side ) ]
                };
                var exchanged = booklet with
                {
                    Sides = [ booklet.Sides[ 0 ] with
                {
                    Pages = [ .. booklet.Sides[ 0 ].Pages.Reverse() ]
                }, .. booklet.Sides.Skip( 1 ) ]
                };
                var manual = PrintPlan( 8, ( "imposition", "booklet" ), ( "duplex", "manual" ) );
                var misfed = manual with
                {
                    Sides = [ .. manual.Sides.Where( side => !side.Back ), .. manual.Sides.Where( side => side.Back ).Reverse() ]
                };
                Check( !PrintFinishing.Simulate( unturned, PrintA5Width, PrintA5Height ).Upright
                       && !PrintFinishing.Simulate( exchanged, PrintA5Width, PrintA5Height ).Order.SequenceEqual( Enumerable.Range( 0, 8 ) )
                       && !PrintFinishing.Simulate( misfed, PrintA5Width, PrintA5Height ).FedInOrder,
                    "The simulation did not catch a back that was not turned, two exchanged pages or backs fed out of order" );
                return Task.CompletedTask;
            } );

        // Issue #597 ("bleed beyond trim", "fold marks", "offsets/calibration", "warnings/hardware limits") with #462
        // ("printer offsets", "sheet fit", "hardware limitations explicitly reported") and #419 ("no undocumented scaling",
        // "sheet fit/printable bounds"): pages that are cut apart stand the bleed of both apart and keep their bleed, folded
        // pages keep it everywhere but at the fold, the offsets move each side as printed and are what a test print measured,
        // crop marks mark every cut outside the bleed and fold marks the fold, and a signature whole sheets cannot make or
        // offsets that reach the printer margin are problems that name themselves instead of a silent change.
        await Test( "Cut pages keep their bleed apart, folded pages meet at the fold, offsets move each printed side, marks stand outside the bleed and impossible settings are problems",
            () =>
            {
                var grid = PrintPlan( 2, ( "imposition", "n-up" ), ( "gridColumns", 2m ), ( "gridRows", 1m ), ( "sheetPaper", "A3" ), ( "bleed", 3m ), ( "duplex", "off" ) );
                Check( PrintedTrim( grid, 0, 0 ) == new PrintBox( 59_000, 43_500, 148_000, 210_000 ) && PrintedTrim( grid, 0, 1 ) == new PrintBox( 213_000, 43_500, 148_000, 210_000 )
                       && grid.Bleed( grid.Sides[ 0 ], 1, PrintA5Width, PrintA5Height ) == new PrintBox( 210_000, 40_500, 154_000, 216_000 )
                       && PrintSheetFit.Of( grid.Settings, PrintA5Width, PrintA5Height ) is { NeededWidth: 308_000, NeededHeight: 216_000, PagesDown: 1, Fits: true },
                    "Cut pages do not stand the bleed of both apart with their whole bleed, or the fit does not count the gutter" );

                var folded = PrintPlan( 4, ( "imposition", "booklet" ), ( "sheetPaper", "A3" ), ( "bleed", 3m ) );
                var outside = folded.Sides[ 0 ];
                Check( folded.Bleed( outside, 0, PrintA5Width, PrintA5Height ) == new PrintBox( 59_000, 40_500, 151_000, 216_000 )
                       && folded.Bleed( outside, 1, PrintA5Width, PrintA5Height ) == new PrintBox( 210_000, 40_500, 151_000, 216_000 ),
                    "Folded pages are not drawn with their bleed on the three edges away from the fold" );

                var marks = PrintSheetMarks.Of( folded, PrintA5Width, PrintA5Height );
                var block = new PrintBox( 59_000, 40_500, 302_000, 216_000 );
                Check( marks.Length == 10 && marks.Where( mark => mark.Fold ).Select( mark => ( mark.X1, mark.X2 ) ).Distinct().SequenceEqual( [ ( 210_000L, 210_000L ) ] )
                                          && marks.Count( mark => mark.Fold ) == 2 && marks.All( mark => !Inside( block, mark.X1, mark.Y1 ) && !Inside( block, mark.X2, mark.Y2 ) ),
                    "A folded sheet does not have its crop marks and fold marks outside the bleed: " + string.Join( "; ", marks ) );
                var gridMarks = PrintSheetMarks.Of( PrintPlan( 4, ( "imposition", "n-up" ) ), 100_000, 100_000 );
                Check( gridMarks.Length == 12 && PrintSheetMarks.Of( PrintPlan( 4, ( "imposition", "n-up" ), ( "bleed", 3m ) ), 100_000, 100_000 ).Length == 16 && gridMarks.All( mark => !mark.Fold ),
                    "A grid does not mark every cut between its pages, or marks a fold it does not have" );

                var shifted = PrintPlan( 2, ( "frontOffsetX", 1.5m ), ( "frontOffsetY", - 0.5m ), ( "backOffsetX", 2m ), ( "sheetPaper", "A3" ) );
                var unshifted = PrintPlan( 2, ( "sheetPaper", "A3" ) );
                Check( PrintedTrim( shifted, 0, 0 ) == PrintedTrim( unshifted, 0, 0 ).Moved( 1_500, - 500 ) && shifted.Sides[ 1 ].Rotated
                       && PrintedTrim( shifted, 1, 0 ) == PrintedTrim( unshifted, 1, 0 ).Moved( 2_000, 0 )
                       && PrintPreviewGuides.ForSide( shifted, 0, PrintA5Width, PrintA5Height ).Pages[ 0 ].Trim == PrintedTrim( shifted, 0, 0 ),
                    "The printer offsets do not move each side, turned or not, as it is printed, or the sheet guides do not show it" );

                // A test print showed the back 1.2 mm right of and 0.8 mm above the front; the opposite offsets make up for it.
                PrintSimulatedPrinter printer = new( 1_200, - 800 );
                ( string Key, object Value )[] calibrated = [ ( "sheetPaper", "A3" ), ( "backOffsetX", - 1.2m ), ( "backOffsetY", 0.8m ) ];
                Check( PrintMisregistration( printer, ( "imposition", "booklet" ), ( "sheetPaper", "A3" ) ) == 1_200
                       && PrintMisregistration( printer, [ ( "imposition", "booklet" ), .. calibrated ] ) == 0 && PrintMisregistration( printer, [ ( "imposition", "n-up" ), .. calibrated ] ) == 0,
                    "Back offsets opposite to the printer's own shift do not bring each back behind its front" );

                // Two A5 pages fill landscape A4 without printer margins: any offset reaches the edge the printer cannot print.
                Check( PrintProblems( ( "imposition", "booklet" ), ( "hardMargin", 0m ) ).IsEmpty
                       && PrintProblems( ( "imposition", "booklet" ), ( "hardMargin", 0m ), ( "frontOffsetX", 1m ) ).SequenceEqual( [ PrintImpositionProblem.OffsetsLeavePrintableArea ] )
                       && PrintProblems( ( "imposition", "booklet" ), ( "frontOffsetX", 1m ) ).SequenceEqual( [ PrintImpositionProblem.PagesDoNotFitSheet ] )
                       && PrintProblems( ( "imposition", "signature-custom" ), ( "signaturePages", 10m ), ( "sheetPaper", "A3" ) ).SequenceEqual( [ PrintImpositionProblem.SignatureIsNotWholeSheets ] )
                       && PrintProblems( ( "imposition", "n-up" ), ( "gridColumns", 3m ) ).SequenceEqual( [ PrintImpositionProblem.PagesDoNotFitSheet ] ),
                    "Offsets into the printer margin, a signature of part sheets or a grid larger than the sheet were not problems" );
                return Task.CompletedTask;

                static bool Inside( PrintBox box, long x, long y ) => x > box.Left && x < box.Left + box.Width && y > box.Top && y < box.Top + box.Height;
            } );

        // Issue #597 ("Verify permutations, no lost/duplicate pages, duplex edges, actual-size/fit") with #462 ("actual
        // print/PDF", "Logical vs imposed preview never changes profile") and #419 ("Export imposed PDF", "no undocumented
        // scaling"): the imposed PDF of a grid has every page once at its own size in its cell, a right-bound grid reads
        // from the right, cut pages stand the bleed apart, offsets move the printed text by exactly their length on the
        // side they belong to, a custom signature of four pages is the booklet itself, and the marks change only the marks.
        await Test( "An imposed PDF places grids, right-bound sides, bleed gutters and printer offsets exactly where the plan says, every page once at its own size",
            async () =>
            {
                var print = await PrintFourNamedPages();
                var logical = PdfPageSource.Open( [ .. print.Pdf ] );
                const double millimetre = 72 / 25.4, a6Width = 105 * millimetre, a6Height = 148 * millimetre;
                ( string Key, object Value )[] portrait = [ ( "sheetOrientation", "portrait" ), ( "hardMargin", 0m ), ( "duplex", "off" ), ( "imposition", "n-up" ) ];

                // A page moves onto its cell as a whole: the footer of page 2 lies one page width further right than that of page 1, each measured from where it stands on its own page.
                var ( grid, sheet ) = await PrintImposed( print, portrait );
                var text = sheet.GetText( 0 ).Text;
                Check( PrintSides( grid.Plan ) == "1F[1,2,3,4]" && sheet.PageCount == 1 && Apart( sheet, 1, 2, a6Width, 0 ) && Apart( sheet, 1, 3, 0, a6Height ) && Apart( sheet, 3, 4, a6Width, 0 )
                       && Enumerable.Range( 1, 30 ).All( number => text.Split( $"Red {number}.\n" ).Length == 2 ) && text.Split( "Strana " ).Length == 5,
                    "The grid does not hold the four pages once each in their cells: " + PrintSides( grid.Plan ) );

                var mirrored = ( await PrintImposed( print, [ .. portrait, ( "binding", "right" ) ] ) ).Sheets;
                Check( Math.Abs( Moved( mirrored, 0, 1 ).Left - Moved( sheet, 0, 2 ).Left ) < 0.05 && Math.Abs( Moved( mirrored, 0, 2 ).Left - Moved( sheet, 0, 1 ).Left ) < 0.05,
                    "A right-bound grid does not read from the right" );

                var bled = ( await PrintImposed( print, ( "imposition", "2-up" ), ( "duplex", "off" ), ( "bleed", 3m ) ) ).Sheets;
                Check( Apart( bled, 1, 2, ( 105 + 6 ) * millimetre, 0 )
                       && Math.Abs( PrintTextBounds( bled, 0, "Strana 1" ).Width - PrintTextBounds( logical, 0, "Strana 1" ).Width ) < 0.01,
                    "Cut pages with bleed are not 6 mm apart, or were scaled" );

                var plain = ( await PrintImposed( print, ( "sheetOrientation", "portrait" ) ) ).Sheets;
                var offset = ( await PrintImposed( print, ( "sheetOrientation", "portrait" ), ( "frontOffsetX", 5m ), ( "backOffsetX", - 3m ) ) ).Sheets;
                Check( Math.Abs( PrintTextBounds( offset, 0, "Strana 1" ).Left - PrintTextBounds( plain, 0, "Strana 1" ).Left - 5 * millimetre ) < 0.05
                       && Math.Abs( PrintTextBounds( offset, 1, "Strana 2" ).Left - PrintTextBounds( plain, 1, "Strana 2" ).Left + 3 * millimetre ) < 0.05
                       && Math.Abs( PrintTextBounds( offset, 0, "Strana 1" ).Top - PrintTextBounds( plain, 0, "Strana 1" ).Top ) < 0.05,
                    "The printer offsets do not move the printed text of the front and the back by exactly their lengths" );

                var ( booklet, bookletSheets ) = await PrintImposed( print, ( "imposition", "booklet" ) );
                var signature = ( await PrintImposed( print, ( "imposition", "signature-custom" ), ( "signaturePages", 4m ) ) ).Imposed;
                var ( marked, markedSheets ) = await PrintImposed( print, ( "imposition", "booklet" ), ( "cropMarks", true ) );
                Check( signature.Pdf.SequenceEqual( booklet.Pdf ) && !marked.Pdf.SequenceEqual( booklet.Pdf ) && markedSheets.GetText( 1 ).Text == bookletSheets.GetText( 1 ).Text,
                    "A custom signature of four pages is not the booklet, or the crop and fold marks changed more than the marks" );

                var partSheets = await PrintImposer.ImposeAsync( print, PrintProfileStating( [ .. PrintNamedFooters, ( "imposition", "signature-custom" ), ( "signaturePages", 6m ), ( "sheetPaper", "A3" ) ] ) );
                Check( partSheets.Pdf.IsEmpty && partSheets.Plan.Problems.SequenceEqual( [ PrintImpositionProblem.SignatureIsNotWholeSheets ] ), "A signature of part sheets still gave a PDF" );
                return;

                // How far the footer of a page moved from where it stands on the page itself to where it stands on a sheet side.
                ( double Left, double Top ) Moved( PdfPageSource sides, int side, int page )
                {
                    var ( onSide, onPage ) = ( PrintTextBounds( sides, side, $"Strana {page}" ), PrintTextBounds( logical, page - 1, $"Strana {page}" ) );
                    return ( onSide.Left - onPage.Left, onSide.Top - onPage.Top );
                }

                // Whether the second page of the first side stands that far right of and below the first, to half a point.
                bool Apart( PdfPageSource sides, int first, int second, double across, double down ) =>
                    Math.Abs( Moved( sides, 0, second ).Left - Moved( sides, 0, first ).Left - across ) < 0.5 && Math.Abs( Moved( sides, 0, second ).Top - Moved( sides, 0, first ).Top - down ) < 0.5;
            } );
        // Issue #688 (transferred #597/#596 acceptance "imposed sheet conformance where supported"; #461 "validate PDF/A
        // conformance rather than label"): the sheets of a PDF/A print claim the same PDF/A level and keep its title and
        // language, as veraPDF 1.28.2 confirmed for booklets with and without crop marks; a plain print's sheets claim no
        // level, and the sheets of a PDF/UA-1 print claim no PDF/UA, because imposition orders the pages for the printer.
        await Test( "The sheets of a PDF/A print claim its PDF/A level and keep its title and language, and imposed sheets never claim PDF/UA",
            async () =>
            {
                var pages = await PrintOnA6( await PrintContentsBook( null, "<h1>Glava</h1><p>Prvi red.</p>", "<h1>Kraj</h1><p>Poslednji red.</p>" ), PrintProfileStating( ( "pdfFormat", "pdf-a-2u" ) ) );
                var sheets = PdfPageSource.Open( [ .. ( await PrintImposer.ImposeAsync( pages, PrintProfileStating( ( "imposition", "booklet" ), ( "cropMarks", true ), ( "bleed", 3m ) ) ) ).Pdf ] );
                var printed = PdfPageSource.Open( [ .. pages.Pdf ] ).GetMetadata();
                Check( sheets.GetConformance().PdfA == PdfAConformance.PdfA2U && sheets.GetMetadata() is var stated && stated.Title == printed.Title && stated.Language == printed.Language
                       && stated.Title is { Length: > 0 },
                    $"The imposed sheets of a PDF/A print do not claim its level or lost its title and language: {sheets.GetConformance().PdfA}" );

                var plain = await PrintFourNamedPages();
                var plainSheets = PdfPageSource.Open( [ .. ( await PrintImposer.ImposeAsync( plain, PrintProfileStating( ( "imposition", "booklet" ) ) ) ).Pdf ] );
                var accessible = await PrintOnA6( await PrintContentsBook( null, "<h1>Glava</h1><p>Prvi red.</p>", "<h1>Kraj</h1><p>Poslednji red.</p>" ), PrintProfileStating( ( "pdfFormat", "pdf-ua-1" ) ) );
                var accessibleSheets = ( await PrintImposer.ImposeAsync( accessible, PrintProfileStating( ( "imposition", "booklet" ) ) ) ).Pdf;
                Check( plainSheets.GetConformance().PdfA == PdfAConformance.None && !Encoding.Latin1.GetString( accessibleSheets.AsSpan() ).Contains( "pdfuaid", StringComparison.Ordinal ),
                    "The sheets of a plain print claim a PDF/A level, or the sheets of a PDF/UA print claim PDF/UA" );
            } );
    }
}
