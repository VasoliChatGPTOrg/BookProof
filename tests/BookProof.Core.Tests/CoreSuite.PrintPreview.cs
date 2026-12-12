using System.Globalization;
using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.Tests;

// The model of the print preview (#446): the units it shows and the way through them, its scale and its guides.
internal sealed partial class CoreSuite
{
    /// <summary>The groups of an arrangement, each as its one-based units from the left with a dash for an empty place.</summary>
    private static string PrintSpreads( PrintPreviewPlan plan, PrintPreviewArrangement arrangement, PrintPreviewSurface surface ) => string.Join( " ",
        plan.Spreads( arrangement, surface ).Select( spread => $"[{string.Join( ",", spread.Units.Select( unit => unit is { } index ? ( index + 1 ).ToString( CultureInfo.InvariantCulture ) : "-" ) )}]" ) );

    private static PrintPreviewPlan PrintPreviewOf( int pages, bool boundRight = false, params ( string Key, object Value )[] settings ) => PrintPreviewPlan.Create( pages, PrintPlan( pages, settings ), boundRight );

    private async Task PrintPreviewChecks()
    {
        // Issue #446 ("independent logical/sheet view", "thumbnail list actual count", "page/sheet side navigation";
        // #418 "single/facing/multi-page grid"): the groups each arrangement shows come from the count of pages and the
        // plan of the sheets alone, so the preview has exactly the pages and sides of the output.
        await Test( "The print preview groups pages as single units or bound spreads and sides as single units or the two sides of a sheet",
            () =>
            {
                var five = PrintPreviewOf( 5 );
                Check( PrintSpreads( five, PrintPreviewArrangement.Single, PrintPreviewSurface.Pages ) == "[1] [2] [3] [4] [5]"
                       && PrintSpreads( five, PrintPreviewArrangement.Multiple, PrintPreviewSurface.Pages ) == "[1,2,3,4,5]" && five.UnitCount( PrintPreviewSurface.Pages ) == 5
                       && PrintSpreads( PrintPreviewOf( 10 ), PrintPreviewArrangement.Multiple, PrintPreviewSurface.Pages ) == "[1,2,3,4,5,6,7,8] [9,10]",
                    "Single and multiple arrangements do not list every page once, the grid by eight" );
                Check( PrintSpreads( five, PrintPreviewArrangement.Facing, PrintPreviewSurface.Pages ) == "[-,1] [2,3] [4,5]"
                       && PrintSpreads( PrintPreviewOf( 6 ), PrintPreviewArrangement.Facing, PrintPreviewSurface.Pages ) == "[-,1] [2,3] [4,5] [6,-]"
                       && PrintSpreads( PrintPreviewOf( 5, true ), PrintPreviewArrangement.Facing, PrintPreviewSurface.Pages ) == "[1,-] [3,2] [5,4]",
                    "Facing pages are not the spreads of the bound book: " + PrintSpreads( PrintPreviewOf( 5, true ), PrintPreviewArrangement.Facing, PrintPreviewSurface.Pages ) );

                // Three pages on both sides of two sheets: 1F[1] 1B[2] 2F[3] 2B[-]; printed by hand, every front comes first.
                var three = PrintPreviewOf( 3 );
                Check( three.UnitCount( PrintPreviewSurface.Sheets ) == 4 && PrintSpreads( three, PrintPreviewArrangement.Single, PrintPreviewSurface.Sheets ) == "[1] [2] [3] [4]"
                                                                          && PrintSpreads( three, PrintPreviewArrangement.Facing, PrintPreviewSurface.Sheets ) == "[1,2] [3,4]"
                                                                          && PrintSpreads( PrintPreviewOf( 3, false, ( "duplex", "manual" ) ), PrintPreviewArrangement.Facing, PrintPreviewSurface.Sheets ) == "[1,3] [2,4]"
                                                                          && PrintSpreads( PrintPreviewOf( 3, false, ( "duplex", "off" ) ), PrintPreviewArrangement.Facing, PrintPreviewSurface.Sheets ) == "[1] [2] [3]",
                    "Facing sides are not the front and back of one sheet" );

                var empty = PrintPreviewOf( 0 );
                Check( empty.Spreads( PrintPreviewArrangement.Facing, PrintPreviewSurface.Pages ).IsEmpty && empty.Spreads( PrintPreviewArrangement.Single, PrintPreviewSurface.Sheets ).IsEmpty
                    && empty.SpreadIndex( PrintPreviewView.Default ) == - 1 && !empty.CanStep( PrintPreviewView.Default, true ) && empty.Step( PrintPreviewView.Default, true ) == PrintPreviewView.Default
                    && empty.Go( PrintPreviewView.Default, 7 ) == PrintPreviewView.Default,
                    "A layout without pages offers something to show or somewhere to go" );
                return Task.CompletedTask;
            } );

        // Issue #446 ("page/sheet side navigation", "booklet preserved on view change", "long books"): stepping moves by
        // group and stops at either end; the view stands on a page and on the side that carries it, so changing surface
        // or arrangement keeps the place and never touches the plan of the sheets.
        await Test( "Print preview navigation steps by group, stops at the ends, and keeps the page and its sheet side through surface and arrangement changes",
            () =>
            {
                // Eight pages as a booklet: 1F[8,1] 1B[2,7] 2F[6,3] 2B[4,5].
                var booklet = PrintPreviewOf( 8, false, ( "imposition", "booklet" ) );
                var sides = PrintSides( booklet.Sheets );
                var view = PrintPreviewView.Default;
                Check( view is { Page: 0, Side: 0, Unit: 0 } && !booklet.CanStep( view, false ) && booklet.Step( view, false ) == view && booklet.CanStep( view, true ),
                    "The first page has a page before it" );

                view = booklet.Step( view, true );
                Check( view is { Page: 1, Side: 1 }, "A step did not take the next page and the side that carries it" );
                view = booklet.Go( view, 4 );
                Check( view is { Page: 4, Side: 3 } && booklet.SideOf( 4 ) == 3 && booklet.SpreadIndex( view ) == 4, "Going to a page did not take its side" );

                var onSheets = view with
                {
                    Surface = PrintPreviewSurface.Sheets
                };
                Check( onSheets is { Unit: 3, Page: 4 } && onSheets with
                {
                    Surface = PrintPreviewSurface.Pages
                } == view, "Changing the surface moved the view" );
                var facing = view with
                {
                    Arrangement = PrintPreviewArrangement.Facing
                };
                Check( booklet.SpreadIndex( facing ) == 2 && booklet.Step( facing, true ) is { Page: 5 } && booklet.Step( facing, false ) is { Page: 1 }
                       && booklet.SpreadIndex( onSheets with
                       {
                           Arrangement = PrintPreviewArrangement.Facing
                       } ) == 1,
                    "Facing navigation did not move by spread" );

                // On the sheet surface a step takes the next side and its first page; the last side has no side after it.
                var side = booklet.Step( onSheets with
                {
                    Side = 0
                }, true );
                Check( side is { Side: 1, Page: 1 } && booklet.Go( side, 99 ) is { Side: 3, Page: 3 } last && !booklet.CanStep( last, true ) && booklet.Go( view, 99 ) is { Page: 7, Side: 0 }
                       && booklet.Go( view, - 5 ) is { Page: 0 },
                    "Sheet navigation did not take the side and its first page, or left the layout" );
                Check( booklet.Normalize( view with
                {
                    Page = 40,
                    Side = 40,
                    ZoomPercent = 5000
                } ) is { Page: 7, Side: 3, ZoomPercent: PrintPreviewScale.MaximumPercent }, "A view beyond the layout was not brought back into it" );

                // A side that carries only a blank keeps the page the view stood on.
                var three = PrintPreviewOf( 3 );
                Check( three.Go( PrintPreviewView.Default with
                {
                    Surface = PrintPreviewSurface.Sheets,
                    Page = 2
                }, 3 ) is { Side: 3, Page: 2 }, "A blank side moved the page" );
                Check( booklet.Sheets.Settings.Kind == PrintImpositionKind.Booklet && PrintSides( booklet.Sheets ) == sides, "Moving through the preview changed the sheets" );

                // A long book in signatures: every page is in exactly one spread and on a side, and stepping visits each page once.
                const int pages = 2001;
                var longBook = PrintPreviewOf( pages, false, ( "imposition", "signature-16" ) );
                var inSpreads = longBook.Spreads( PrintPreviewArrangement.Facing, PrintPreviewSurface.Pages ).SelectMany( spread => spread.Units.OfType<int>() ).ToArray();
                var steps = 0;
                for ( var walking = PrintPreviewView.Default; longBook.CanStep( walking, true ); walking = longBook.Step( walking, true ) )
                {
                    steps ++;
                }

                Check( inSpreads.SequenceEqual( Enumerable.Range( 0, pages ) ) && Enumerable.Range( 0, pages ).All( page => longBook.SideOf( page ) >= 0 ) && steps == pages - 1
                       && longBook.UnitCount( PrintPreviewSurface.Sheets ) == longBook.Sheets.Sides.Length,
                    "A long book lost a page in its spreads, on its sides or on the way through: " + steps );
                return Task.CompletedTask;
            } );

        // Issue #446 ("range and zoom/actual size with calibrated limitations", "narrow widths", "no clipping"): fitting
        // shows the whole content inside the viewport within the limits; actual size is the paper's size on a display that
        // reports its density truthfully, corrected by a calibration factor; stated percentages stay within the limits.
        await Test( "The print preview fits its content into the viewport, shows actual size by the display density and its calibration, and keeps zoom within its limits",
            () =>
            {
                var fit = PrintPreviewView.Default;

                Check( PrintPreviewScale.Percent( fit, 300, 600, 200, 800 ) == 50 && PrintPreviewScale.Percent( fit, 300, 600, 400, 400 ) == 50 && PrintPreviewScale.Percent( fit, 300, 600, 200, 800, 2 ) == 25,
                    "Fitting did not take the smaller of the two scales or ignored the calibration" );
                Check( PrintPreviewScale.Percent( fit, 300, 600, 4000, 8000 ) == PrintPreviewScale.MaximumPercent && PrintPreviewScale.Percent( fit, 300, 600, 10, 10 ) == PrintPreviewScale.MinimumPercent
                    && PrintPreviewScale.Percent( fit, 300, 600, 0, 800 ) == PrintPreviewScale.ActualSizePercent && PrintPreviewScale.Percent( fit, 0, 0, 200, 800 ) == PrintPreviewScale.ActualSizePercent,
                    "Fitting left the limits, or scaled without a viewport or content" );

                // What fits is never larger than the viewport: 419.53pt x 595.28pt (A5) in 333 x 517 pixels.
                var percent = PrintPreviewScale.Percent( fit, 419.53, 595.28, 333, 517 );
                var pixels = PrintPreviewScale.PixelsPerPointAt( percent );
                Check( 419.53 * pixels <= 333 && 595.28 * pixels <= 517 && 419.53 * PrintPreviewScale.PixelsPerPointAt( percent + 0.2m ) > 333, "A fitted page is clipped by its viewport or smaller than it needs to be: " + percent );

                Check( PrintPreviewScale.Percent( fit with
                {
                    Zoom = PrintPreviewZoom.ActualSize
                }, 300, 600, 10, 10 ) == 100 && Near( PrintPreviewScale.PixelsPerPointAt( 100 ), 96.0 / 72 ) && Near( PrintPreviewScale.PixelsPerPointAt( 150 ), 2 ) && Near( PrintPreviewScale.PixelsPerPointAt( 100, 1.5 ), 2 ),
                    "Actual size is not 96 pixels to the inch times the calibration" );
                Check( PrintPreviewScale.Percent( Custom( 250 ), 300, 600, 10, 10 ) == 250 && PrintPreviewScale.Percent( Custom( 5000 ), 300, 600, 10, 10 ) == 800 && PrintPreviewScale.Percent( Custom( 1 ), 300, 600, 10, 10 ) == 10,
                    "A stated percentage was not used or left the limits" );
                Check( PrintPreviewScale.Step( 100, true ) == 125 && PrintPreviewScale.Step( 100, false ) == 75 && PrintPreviewScale.Step( 110, true ) == 125 && PrintPreviewScale.Step( 110, false ) == 100
                       && PrintPreviewScale.Step( 800, true ) == 800 && PrintPreviewScale.Step( 10, false ) == 10,
                    "Zoom steps do not move between the stated percentages" );
                return Task.CompletedTask;

                static bool Near( double value, double expected ) => Math.Abs( value - expected ) < 1e-9;

                PrintPreviewView Custom( decimal stated ) => fit with
                {
                    Zoom = PrintPreviewZoom.Custom,
                    ZoomPercent = stated
                };
            } );

        // Issue #416 (V17 oddEven "Positive values move odd pages right and even pages left"; "no silent clamping"): the shift moves
        // the text area of odd pages right and of even pages left by the same amount, keeps its size, and a shift wider than a side
        // margin is named as a text area outside the trim instead of being clamped.
        await Test( "Print odd/even shift moves odd pages right and even pages left and names a text area pushed past the trim",
            () =>
            {
                var odd = PrintPreviewGuides.ForPage( PrintProfileStating( ( "oddEven", 2m ) ), 0, PrintA5Width, PrintA5Height );
                var even = PrintPreviewGuides.ForPage( PrintProfileStating( ( "oddEven", 2m ) ), 1, PrintA5Width, PrintA5Height );
                Check( odd.Text == new PrintBox( 29_000, 18_000, 105_000, 170_000 ) && even.Text == new PrintBox( 14_000, 18_000, 105_000, 170_000 )
                    && odd.Problems.IsEmpty && even.Problems.IsEmpty,
                    "The odd/even shift did not move odd pages right and even pages left: " + odd.Text + " " + even.Text );
                var back = PrintPreviewGuides.ForPage( PrintProfileStating( ( "oddEven", - 2m ) ), 0, PrintA5Width, PrintA5Height );
                var past = PrintPreviewGuides.ForPage( PrintProfileStating( ( "margin", "narrow" ), ( "oddEven", 15m ) ), 0, PrintA5Width, PrintA5Height );
                Check( back.Text == new PrintBox( 25_000, 18_000, 105_000, 170_000 ) && past.Problems.SequenceEqual( [ PrintGuideProblem.TextAreaOutsideTrim ] )
                    && PrintSettingRegistry.Find( "oddEven" ) is { NotAppliedIssue: null, Printed: true },
                    "A negative shift did not move odd pages left, or a shift past the trim was not named: " + back.Text );
                return Task.CompletedTask;
            } );

        // Issue #446 ("trim/media/bleed/hard margins and guides separate, warnings on impossible layout, no clipping";
        // #416 "trim/bleed/safe areas separately", "no silent clamping"): each guide is its own box worked out from the
        // profile and the sheets, mirrored margins follow the page's side, and a layout that cannot be printed is said so.
        await Test( "Print preview guides give trim, bleed, text area, media and printable area as separate boxes and name layouts that cannot be printed",
            () =>
            {
                // The default profile: mirrored book margins 18/16/22/23 mm, a 4 mm gutter at the binding on the left.
                var first = PrintPreviewGuides.ForPage( PrintProfileStating( ( "bleed", 3m ) ), 0, PrintA5Width, PrintA5Height );
                var second = PrintPreviewGuides.ForPage( PrintProfileStating(), 1, PrintA5Width, PrintA5Height );
                Check( first.Trim == new PrintBox( 0, 0, 148_000, 210_000 ) && first.Bleed == new PrintBox( - 3_000, - 3_000, 154_000, 216_000 ) && first.Text == new PrintBox( 27_000, 18_000, 105_000, 170_000 )
                       && first.Problems.IsEmpty && !first.BookMarginsMayDiffer,
                    "The guides of the first page are not its trim, bleed and text area: " + first.Text );
                Check( second.Text == new PrintBox( 16_000, 18_000, 105_000, 170_000 ) && second.Bleed == second.Trim
                    && PrintPreviewGuides.ForPage( PrintProfileStating( ( "binding", "right" ) ), 0, PrintA5Width, PrintA5Height ).Text == second.Text,
                    "Mirrored margins did not follow the side of the page: " + second.Text );
                Check( PrintPreviewGuides.ForPage( PrintProfileStating( ( "margin", "wide" ) ), 0, 100_000, 150_000 ) is { Text.IsEmpty: true } narrow && narrow.Problems.SequenceEqual( [ PrintGuideProblem.TextAreaIsEmpty ] )
                    && narrow.Trim == new PrintBox( 0, 0, 100_000, 150_000 ) && PrintPreviewGuides.ForPage( PrintProfileStating( ( "docMargins", true ) ), 0, PrintA5Width, PrintA5Height ).BookMarginsMayDiffer,
                    "Margins that leave no text area were clamped or not reported, or the book's own margins were not flagged" );

                // A booklet on A4 landscape: two A5 pages fill the sheet's height, so the 3 mm hard margin cuts into them.
                var plan = PrintPlan( 8, ( "imposition", "booklet" ) );
                var front = PrintPreviewGuides.ForSide( plan, 0, PrintA5Width, PrintA5Height );
                Check( front.Media == new PrintBox( 0, 0, 297_000, 210_000 ) && front.Printable == new PrintBox( 3_000, 3_000, 291_000, 204_000 )
                                                                             && front.Pages.Select( page => ( page.Page, page.Trim ) ).SequenceEqual( [ ( 7, new PrintBox( 500, 0, 148_000, 210_000 ) ), ( 0, new PrintBox( 148_500, 0, 148_000, 210_000 ) ) ] )
                                                                             && front.Problems.SequenceEqual( [ PrintGuideProblem.PageOutsidePrintableArea ] ) && plan.Problems.Contains( PrintImpositionProblem.PagesDoNotFitSheet ),
                    "The guides of a sheet side are not its media, printable area and placed pages" );

                // The back is printed turned by half a turn, so its first page stands on the right.
                var back = PrintPreviewGuides.ForSide( PrintPlan( 8, ( "imposition", "booklet" ), ( "hardMargin", 0m ), ( "bleed", 0m ) ), 1, PrintA5Width, PrintA5Height );
                Check( back.Pages.Select( page => ( page.Page, page.Trim.Left ) ).SequenceEqual( [ ( ( int? ) 1, 148_500L ), ( 6, 500L ) ] ) && back.Problems.IsEmpty && back.Printable == back.Media,
                    "A turned side does not show its pages where they are printed" );
                var bled = PrintPreviewGuides.ForSide( PrintPlan( 2, ( "sheetPaper", "A3" ), ( "bleed", 3m ) ), 0, PrintA5Width, PrintA5Height );
                Check( bled.Pages.Single() is { Page: 0 } placed && placed.Bleed == placed.Trim.Inset( - 3_000, - 3_000, - 3_000, - 3_000 ) && bled.Printable.Contains( placed.Bleed ) && bled.Problems.IsEmpty,
                    "A page with bleed inside the printable area was reported or lost its bleed" );

                var tiny = PrintImpositionPlan.Create( 1, 20_000, 20_000, new( PrintImpositionKind.Sequential, 0, PrintSheetDuplex.Off, 50_000, 50_000, 30_000, 0, 0, false ) );
                Check( PrintPreviewGuides.ForSide( tiny, 0, 20_000, 20_000 ).Problems.SequenceEqual( [ PrintGuideProblem.PrintableAreaIsEmpty ] ), "Hard margins that leave no printable area were not reported" );
                return Task.CompletedTask;
            } );

        // Issue #446 ("Use same immutable paginated and imposed artifacts for preview/output"; "Preserve ... canonical
        // EPUB"): the print is made from an immutable snapshot of the Revision as it reads with its valid drafts, and
        // taking it changes neither the book, its drafts nor the history; a draft that cannot be staged is refused.
        await Test( "The Revision snapshot for output reads valid drafts, leaves the book, drafts and history untouched, and refuses an invalid draft",
            async () =>
            {
                var session = await CssSession();
                var before = BookSnapshots( session );
                Check( Source( await session.CaptureRevisionWithDraftsAsync(), "a.xhtml" ).Contains( "Alpha", StringComparison.Ordinal ), "The snapshot of a Revision without drafts is not the Revision" );

                var buffer = session.Open( BookSide.Revision, "a.xhtml" );
                buffer.Update( buffer.Draft.Replace( "Alpha", "Omega", StringComparison.Ordinal ) );
                var version = session.ChangeVersion;
                var drafted = Source( await session.CaptureRevisionWithDraftsAsync(), "a.xhtml" );
                Check( drafted.Contains( "Omega", StringComparison.Ordinal ) && !drafted.Contains( "Alpha", StringComparison.Ordinal ), "The snapshot does not read the draft: " + drafted );
                Check( SameBooks( session, before.Original, before.Revision ) && buffer.Modified && session.ChangeVersion == version && !session.CanUndo, "Taking the snapshot changed the book, the draft or the history" );

                buffer.Update( "<html" );
                Check( ( await TransformRefusal( () => session.CaptureRevisionWithDraftsAsync() ) ).Length > 0 && SameBooks( session, before.Original, before.Revision ), "An invalid draft was staged into the snapshot" );
                Check( await TransformRefusal( () => new EditingSession( new ReviewProject() ).CaptureRevisionWithDraftsAsync() ) == ErrorText.OpenARevisionEPUBFirst, "A snapshot was taken without a Revision" );
                return;

                static string Source( BookSnapshot snapshot, string path ) => snapshot.TryGetResource( path, out var bytes ) ? Encoding.UTF8.GetString( bytes.AsSpan() ) : "";
            } );

        // Issue #418 ("Output preflight, cancel/progress, atomic safe save, no source changes"): the PDF and the report of a
        // print are written whole under their own extension and never over a file the project reads; an empty print, a
        // foreign extension and a protected path are refused and leave the destination as it was.
        await Test( "A print's PDF and report are written whole, only under their extension and never over an input or as an empty file",
            async () =>
            {
                var folder = Directory.CreateTempSubdirectory( "bookproof-print-output" ).FullName;
                try
                {
                    var pdf = Path.Combine( folder, "book.pdf" );
                    ImmutableArray<byte> bytes = [ .. "%PDF-1.7 test"u8 ];
                    await PrintOutputFiles.WritePdfAsync( bytes, pdf, [ null ] );
                    Check( ( await File.ReadAllBytesAsync( pdf ) ).SequenceEqual( bytes ) && Directory.GetFiles( folder ).Length == 1, "The PDF was not written whole, or a temporary file stayed" );

                    var refusals = new[]
                    {
                        await PrintOutputFailure( () => PrintOutputFiles.WritePdfAsync( [], pdf, [] ) ),
                        await PrintOutputFailure( () => PrintOutputFiles.WritePdfAsync( [ 1, 2 ], pdf, [ pdf ] ) ),
                        await PrintOutputFailure( () => PrintOutputFiles.WritePdfAsync( [ 1, 2 ], Path.Combine( folder, "book.epub" ), [] ) ),
                        await PrintOutputFailure( () => PrintOutputFiles.WriteReportAsync( "report", pdf, [] ) )
                    };
                    Check( refusals.SequenceEqual( [ ErrorText.ThePrintHasNothingToWrite, ErrorText.ThePrintPdfMustUseADifferentPath, ErrorText.ChoosePrintPdfDestination, ErrorText.ChoosePrintReportDestination ] ),
                        "A refused output did not say why: " + string.Join( " | ", refusals ) );
                    Check( ( await File.ReadAllBytesAsync( pdf ) ).SequenceEqual( bytes ) && Directory.GetFiles( folder ).Length == 1, "A refused output changed the destination or left a file" );

                    var report = Path.Combine( folder, "report.txt" );
                    await PrintOutputFiles.WriteReportAsync( "first\nsecond", report, [ pdf ] );
                    Check( await File.ReadAllTextAsync( report ) == "first\nsecond", "The report was not written as given" );
                }
                finally
                {
                    Directory.Delete( folder, true );
                }

                return;

                // A refused write says why: as a refusal of the operation, or as a destination that is not the right kind of file.
                static async Task<string> PrintOutputFailure( Func<Task> write )
                {
                    try
                    {
                        await write();
                        return "";
                    }
                    catch ( Exception refused ) when ( refused is BookOperationRefusedException or InvalidDataException )
                    {
                        return refused.Message;
                    }
                }
            } );
    }
}
