namespace Vipl.BookProof.PrintModel.Tests;

// The completion of the print preview (#591): the before and after comparison of two prints, sharp images at high zoom,
// the numbers a sheet that cannot be imposed is explained with, and the widths of the preview pane.
internal sealed partial class PrintModelSuite
{
    private async Task PrintComparisonChecks()
    {
        // Issue #591 ("Implement before/after print comparison"): two prints are compared page by page by the text the
        // engine laid out on each, so a page counts as changed exactly where its text or its existence differs, and the
        // print of the Revision is compared with the Original where the project has one, otherwise with the profile before
        // its last change.
        await Test( "A print comparison names the pages whose laid-out text differs or that one print lacks, and compares with the Original before an earlier profile",
            () =>
            {
                var same = PrintComparison.Create( [ "Alpha", "Beta" ], [ "Alpha", "Beta" ] );
                Check( same is { Same: true, BeforePageCount: 2, AfterPageCount: 2 } && !same.Differs( 0 ) && !same.Differs( 1 ), "Two prints of the same pages were said to differ" );

                // One word changed on the second page, which pushed a line onto a new third page.
                var grown = PrintComparison.Create( [ "Alpha", "Beta gamma" ], [ "Alpha", "Beta delta", "gamma" ] );
                Check( grown.ChangedPages.SequenceEqual( [ 1, 2 ] ) && !grown.Differs( 0 ) && grown.Differs( 2 ) && grown is { Same: false, BeforePageCount: 2, AfterPageCount: 3 },
                    "A changed page and a page only the after print has were not both named: " + string.Join( ",", grown.ChangedPages ) );
                Check( PrintComparison.Create( [ "Alpha", "Beta", "Gamma" ], [ "Alpha" ] ).ChangedPages.SequenceEqual( [ 1, 2 ] ), "Pages only the before print has were not named" );

                // Text is compared character for character: case, Unicode normalization and Cyrillic are never folded.
                Check( PrintComparison.Create( [ "Ćirilica Ђ" ], [ "Ćirilica Ђ" ] ).Differs( 0 ) && PrintComparison.Create( [ "abc" ], [ "ABC" ] ).Differs( 0 )
                       && PrintComparison.Create( [ "Ђурђевдан" ], [ "Ђурђевдан" ] ).Same,
                    "The comparison folded characters that print differently" );

                // A side of a sheet differs where one of its pages does; a blank place differs nowhere.
                Check( !grown.Differs( new PrintSheetSide( 0, false, [ 0, null ], false, 0 ) ) && grown.Differs( new PrintSheetSide( 0, true, [ null, 1 ], false, 0 ) ),
                    "A sheet side did not differ exactly where one of its pages differs" );

                Check( PrintComparison.BasisFor( true, true ) == PrintComparisonBasis.Original && PrintComparison.BasisFor( true, false ) == PrintComparisonBasis.Original
                    && PrintComparison.BasisFor( false, true ) == PrintComparisonBasis.EarlierProfile && PrintComparison.BasisFor( false, false ) is null,
                    "The print was not compared with the Original first and the earlier profile second, or something was compared with nothing" );
                return Task.CompletedTask;
            } );

        // Issue #591 ("Implement before/after print comparison" from "the same artifact as the PDF"; "Preserve original"): the
        // before print of the Original is made from an immutable snapshot of the Original as it is, which taking it never
        // changes, even while the Revision holds an invalid draft; without an Original there is none.
        await Test( "The Original snapshot for the before print reads the Original as it is and changes neither book, draft nor history",
            async () =>
            {
                var session = await CssSession();
                var invalid = session.Open( BookSide.Revision, "b.xhtml" );
                invalid.Update( "<html" );
                var ( books, history ) = ( BookSnapshots( session ), session.ChangeVersion );
                var original = session.CaptureOriginal() ?? throw new InvalidOperationException( "No snapshot of the Original was taken" );
                Check( original.TryGetResource( "a.xhtml", out var bytes ) && Encoding.UTF8.GetString( bytes.AsSpan() ).Contains( "Alpha", StringComparison.Ordinal ) && !original.TryGetResource( "b.xhtml", out _ ),
                    "The snapshot is not the Original" );
                Check( SameBooks( session, books.Original, books.Revision ) && invalid is { Modified: true, Draft: "<html" } && session.ChangeVersion == history && !session.CanUndo,
                    "Taking the snapshot changed a book, the invalid draft or the history" );
                Check( new EditingSession( new ReviewProject() ).CaptureOriginal() is null, "A snapshot was taken without an Original" );
                await Task.CompletedTask;
            } );

        // Issue #591 ("high-zoom rerasterization"): beyond the preview's own resolution a zoomed unit is rendered again at a
        // resolution that serves the screen, in doubling steps so that each zoom step does not render again, but never past
        // the configured maximum or a pixel budget that bounds the memory of one image.
        await Test( "A zoomed print preview unit is rendered sharper in doubling steps up to the maximum resolution and the pixel budget",
            () =>
            {
                Check( Dpi( 75 ) == 110 && Dpi( 100 ) == 110, $"A scale the preview's own images serve was rendered again: {Dpi( 75 )}, {Dpi( 100 )}" );
                Check( Dpi( 150 ) == 220 && Dpi( 100, scaling: 2 ) == 220 && Dpi( 300 ) == 440, "A zoomed unit, or one on a dense screen, was not rendered at the doubled resolution that serves it" );
                Check( Dpi( 800 ) == 440 && Dpi( 300, maximum: 300 ) == 300, "The resolution went past the configured maximum" );

                // An A3 sheet side at 440 dpi would be 5143 x 7273 pixels; the budget brings it down and the preview's own resolution stays the floor.
                const double a3Width = 841.89, a3Height = 1190.55;
                var sheet = Dpi( 800, width: a3Width, height: a3Height );
                Check( sheet is > 110 and < 440 && sheet / 72.0 * a3Width * ( sheet / 72.0 ) * a3Height <= PrintPreviewScale.MaximumRasterPixels, "One image went past the pixel budget: " + sheet );
                Check( Dpi( 800, width: 100_000, height: 100_000 ) == 110 && PrintPreviewScale.RasterDpi( double.NaN, 1, 110, 440, 419.53, 595.28 ) == 110 && Dpi( 10, maximum: 100 ) == 110,
                    "A huge unit, an unknown scale or a maximum below the preview's resolution did not fall back to the preview's own images" );
                return Task.CompletedTask;

                // The resolution of an A5 page, unless another size is given, for a preview of 110 dpi at a percentage of actual size.
                static int Dpi( decimal percent, double scaling = 1, int maximum = 440, double width = 419.53, double height = 595.28 ) =>
                    PrintPreviewScale.RasterDpi( PrintPreviewScale.PixelsPerPointAt( percent ), scaling, 110, maximum, width, height );
            } );

        // Issue #591 ("review default unimposable-sheet message"): a sheet that cannot carry the pages is explained with
        // what the pages need and what the sheet offers, from the same arithmetic that decides the problem.
        await Test( "A sheet that cannot be imposed states what the pages need and what its printable area offers",
            () =>
            {
                // Two A5 pages side by side on landscape A4 with the default 3 mm printer margin.
                var plan = PrintPlan( 8, ( "imposition", "booklet" ) );
                var fit = PrintSheetFit.Of( plan.Settings, PrintA5Width, PrintA5Height );
                Check( fit is { PagesAcross: 2, NeededWidth: 296_000, NeededHeight: 210_000, PrintableWidth: 291_000, PrintableHeight: 204_000, Fits: false }
                       && plan.Problems.Contains( PrintImpositionProblem.PagesDoNotFitSheet ),
                    $"The fit of the booklet is not what its pages need against the printable area: {fit}" );
                var bled = PrintSheetFit.Of( PrintPlan( 8, ( "imposition", "booklet" ), ( "hardMargin", 0m ), ( "bleed", 3m ) ).Settings, PrintA5Width, PrintA5Height );
                var room = PrintSheetFit.Of( PrintPlan( 8, ( "imposition", "booklet" ), ( "hardMargin", 0m ), ( "bleed", 0m ) ).Settings, PrintA5Width, PrintA5Height );
                Check( bled is { NeededWidth: 302_000, NeededHeight: 216_000, Fits: false } && room is { Fits: true } && PrintPlan( 8, ( "imposition", "booklet" ), ( "hardMargin", 0m ), ( "bleed", 0m ) ).Problems.IsEmpty,
                    "The bleed was not added around the block, or a sheet that fits was refused" );
                return Task.CompletedTask;
            } );

        // Issue #591 ("independent pane weights"): the widths of the Revision and the print preview are kept apart from the
        // two book sides of Compare and survive the project file; invalid widths fall back to an even split.
        await Test( "The print preview pane keeps its own widths apart from the Compare panes and restores them from the project",
            async () =>
            {
                var book = await Html( "<p>Pane widths do not change the book.</p>" );
                var saved = new WorkspaceState
                {
                    TwoWayPaneWeights = [ 2, 3 ],
                    PrintPreviewPaneWeights = [ 1, 3 ]
                };
                var clean = WorkspaceState.Restore( saved, null, book, false );
                Check( clean.PrintPreviewWeights().SequenceEqual( [ .25, .75 ] ) && Math.Abs( clean.SourcePaneWeights( 2 )[ 0 ] - .4 ) < 1e-9, "The print preview widths are not kept apart from the Compare widths" );
                var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
                try
                {
                    await new ReviewProject
                    {
                        After = book,
                        Workspace = clean
                    }.SaveAsync( path );
                    var loaded = await ReviewProject.LoadAsync( path );
                    Check( loaded.Workspace.PrintPreviewWeights().SequenceEqual( [ .25, .75 ] ) && loaded.Workspace.TwoWayPaneWeights.SequenceEqual( clean.TwoWayPaneWeights ),
                        "The print preview widths did not survive the project file" );
                }
                finally
                {
                    File.Delete( path );
                }

                saved.PrintPreviewPaneWeights = [ double.PositiveInfinity, 1 ];
                Check( WorkspaceState.Restore( saved, null, book, false ).PrintPreviewWeights().SequenceEqual( [ .5, .5 ] ) && new WorkspaceState().PrintPreviewWeights().SequenceEqual( [ .5, .5 ] ),
                    "Invalid or missing print preview widths did not fall back to an even split" );
            } );
    }
}
