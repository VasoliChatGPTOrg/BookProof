using Vipl.BookProof.App.Print;
using Vipl.BookProof.Print;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    // Issue #597 ("N-up beyond two", "right-to-left binding", "offsets/calibration", "advanced inspector/ribbon access",
    // "warnings/hardware limits", "Verify ... duplex edges, actual-size/fit and GUI captures"; existing sheet preview and
    // export of #446/#418 reused, not duplicated) with #462 ("V17 direct controls and advanced inspector", "Logical vs
    // imposed preview never changes profile, sheet-side mapping"): the sheet view shows a grid with one trim per cell, a
    // right-bound grid read from the right, printer offsets that move the printed side and the warning when they reach
    // the printer margin; the calibration command reveals the offsets in the inspector; Export PDF writes those same
    // sheets; nothing of the book, its drafts or its history changes.
    private void PrintImpositionChecks() => Test( "Print imposition shows grids, right-bound sides, printer offsets and their warning on the sheet view, reveals the calibration and exports the same sheets",
        () =>
    {
        var studio = OpenPrintBook( 40 );
        StatePrint( studio,
            ( "paper", PrintSettingValue.Of( "A6" ) ),
            ( "sheetPaper", PrintSettingValue.Of( "A4" ) ),
            ( "sheetOrientation", PrintSettingValue.Of( "portrait" ) ),
            ( "hardMargin", PrintSettingValue.Of( 0m ) ),
            ( "imposition", PrintSettingValue.Of( "n-up" ) ),
            ( "cropMarks", PrintSettingValue.Of( true ) ) );
        var revision = Snapshot( studio.Session.Project.After! );
        Execute( studio, "workspace-print" );
        var preview = studio.PrintPreview;
        Pump( () => studio.PrintPreviewTask );
        Execute( studio, "print-view-sheet" );
        Pump( preview.ImagesTask );
        studio.UpdateLayout();

        // A two-by-two grid of A6 pages fills portrait A4: four trims on the side, pages one to four row by row.
        var grid = preview.Artifacts ?? throw new InvalidOperationException( "No print was shown: " + preview.Message );
        var side = preview.ShownUnits.Single();
        Check( grid.Sheets.Problems.IsEmpty && grid.Sheets.Settings.Kind == PrintImpositionKind.Grid && grid.Sheets.Sides[ 0 ].Pages.SequenceEqual( [ 0, 1, 2, 3 ] )
               && side.Guides.Count( guide => guide.Kind == PrintGuideKind.Trim ) == 4 && side.Guides.Count( guide => guide.Kind == PrintGuideKind.Printable ) == 1
               && preview.ThumbnailCount == grid.Sheets.Sides.Length && grid.Sheets.Sides.Length == 2 * grid.Sheets.SheetCount,
            $"The sheet view does not show the grid with a trim for each page: {grid.Sheets.Sides.Length} sides, {side.Guides.Length} guides" );
        SaveCapture( studio, "print-preview-sheet-grid.png" );

        // Bound on the right, each row reads from the right; the trims the view draws follow the pages.
        StatePrint( studio, ( "binding", PrintSettingValue.Of( "right" ) ) );
        Pump( () => studio.PrintPreviewTask );
        var mirrored = preview.Artifacts!;
        var placed = PrintPreviewGuides.ForSide( mirrored.Sheets, 0, mirrored.PageWidthMicrometers, mirrored.PageHeightMicrometers ).Pages;
        Check( mirrored.Sheets.Sides[ 0 ].Pages.SequenceEqual( [ 1, 0, 3, 2 ] ) && placed.Single( page => page.Page == 0 ).Trim.Left > placed.Single( page => page.Page == 1 ).Trim.Left
                                                                                && PrintFinishing.Simulate( mirrored.Sheets, mirrored.PageWidthMicrometers, mirrored.PageHeightMicrometers ).Order
                                                                                    .SequenceEqual( Enumerable.Range( 0, mirrored.PageCount ) ),
            "A right-bound grid is not read from the right, or does not finish as the book in order" );

        // The calibration command reveals the front offset in the inspector; an offset that reaches the printer margin is a warning with its numbers, and nothing is shown scaled.
        SelectRibbonPage( studio, StudioRibbonTab.PrintOutput );
        var panel = studio.PrintSettings;
        var revealed = panel.Profile;
        Execute( studio, "print-printer-offsets" );
        Check( panel.ShownCategory == PrintSettingCategory.SheetAndBinding && panel.Editor( "frontOffsetX" ) is NumericUpDown && panel.Editor( "backOffsetY" ) is NumericUpDown && panel.Profile == revealed,
            "The calibration command did not reveal the printer offsets" );
        StatePrint( studio, ( "frontOffsetX", PrintSettingValue.Of( 1m ) ) );
        Pump( () => studio.PrintPreviewTask );
        var reaching = preview.Artifacts!;
        Check( reaching.Sheets.Problems.SequenceEqual( [ PrintImpositionProblem.OffsetsLeavePrintableArea ] ) && reaching.SheetsPdf.IsEmpty && preview.ShownUnits.Count == 0
               && preview.Message == UiText.Format( UiText.PrintPreviewOffsetsLeavePrintableArea, 212, 296, 210, 297 ),
            "Offsets into the printer margin were not a warning with their numbers: " + preview.Message );

        // With a printer margin of 5 mm on A3 the offset fits: the printed side moves by it, and Export PDF writes the same sheets.
        StatePrint( studio, ( "sheetPaper", PrintSettingValue.Of( "A3" ) ), ( "hardMargin", PrintSettingValue.Of( 5m ) ), ( "bleed", PrintSettingValue.Of( 3m ) ) );
        Pump( () => studio.PrintPreviewTask );
        Pump( preview.ImagesTask );
        studio.UpdateLayout();
        var shifted = preview.Artifacts!;
        var unshifted = shifted.Sheets with
        {
            Settings = shifted.Sheets.Settings with
            {
                Offsets = default
            }
        };
        Check( shifted.Sheets.Problems.IsEmpty && preview.ShownUnits.Count == 1
               && PrintPreviewGuides.ForSide( shifted.Sheets, 0, shifted.PageWidthMicrometers, shifted.PageHeightMicrometers ).Pages[ 0 ].Trim.Left
               == PrintPreviewGuides.ForSide( unshifted, 0, shifted.PageWidthMicrometers, shifted.PageHeightMicrometers ).Pages[ 0 ].Trim.Left + 1_000,
            "The sheet view does not show the side moved by its printer offset" );
        SaveCapture( studio, "print-preview-sheet-grid-calibrated.png" );
        var pdf = Path.Combine( TempDirectory, "print-imposition.pdf" );
        File.Delete( pdf );
        Pump( studio.ExportPrintPdfToAsync( pdf ) );
        Check( File.Exists( pdf ) && File.ReadAllBytes( pdf ).SequenceEqual( shifted.SheetsPdf ), "Export PDF did not write the sheets the view shows" );

        Check( Preserved( studio.Session.Project.After!, revision ) && studio.Session.Buffers.All( buffer => !buffer.Modified ), "Imposition changed the book or a draft" );
        studio.CloseTestSession();
    } );
}
