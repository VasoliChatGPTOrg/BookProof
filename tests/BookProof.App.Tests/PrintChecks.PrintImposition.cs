using Vipl.BookProof.Print;

namespace Vipl.BookProof.App.Tests;

public sealed partial class PrintChecks
{
    /// <summary>
    /// Runs a check in the Print workspace of a book printed with these settings. One owner for the steps around the margin
    /// (#416), imposition (#597) and page size (#419) checks: printing must have changed neither the book nor a draft.
    /// </summary>
    private void PrintBookCheck( ( string Key, PrintSettingValue Value )[] settings, Action<StudioWindow, PrintPreviewPanel> check )
    {
        var studio = OpenPrintBook( 40 );
        StatePrint( studio, settings );
        var revision = Snapshot( studio.Session.Project.After! );
        Execute( studio, "workspace-print" );
        Pump( studio.WhenIdleAsync() );
        check( studio, studio.PrintPreview );
        Assert.True( Preserved( studio.Session.Project.After!, revision ) && studio.Session.Buffers.All( buffer => !buffer.Modified ), "Printing changed the book or a draft" );
    }

    /// <summary>Runs a check on the sheet view of such a book; in the end Export PDF must write the sheets the view shows.</summary>
    private void PrintSheetCheck( string exported, ( string Key, PrintSettingValue Value )[] settings, Action<StudioWindow, PrintPreviewPanel> check ) => PrintBookCheck( settings,
        ( studio, preview ) =>
    {
        Execute( studio, "print-view-sheet" );
        ShowPrintedSheets( studio );
        check( studio, preview );

        var pdf = Path.Combine( TempDirectory, exported );
        File.Delete( pdf );
        Pump( studio.ExportPrintPdfToAsync( pdf ) );
        Assert.True( File.Exists( pdf ) && File.ReadAllBytes( pdf ).SequenceEqual( preview.Artifacts!.SheetsPdf ), "Export PDF did not write the sheets the view shows" );
    } );

    /// <summary>Waits until the preview shows the print of the profile as it stands, with its images and its layout.</summary>
    private static void ShowPrintedSheets( StudioWindow studio )
    {
        Pump( studio.WhenIdleAsync() );
        Pump( studio.PrintPreview.ImagesTask );
        studio.UpdateLayout();
    }

    // Issue #597 ("N-up beyond two", "right-to-left binding", "offsets/calibration", "advanced inspector/ribbon access",
    // "warnings/hardware limits", "Verify ... duplex edges, actual-size/fit and GUI captures"; existing sheet preview and
    // export of #446/#418 reused, not duplicated) with #462 ("V17 direct controls and advanced inspector", "Logical vs
    // imposed preview never changes profile, sheet-side mapping"): the sheet view shows a grid with one trim per cell, a
    // right-bound grid read from the right, printer offsets that move the printed side and the warning when they reach
    // the printer margin; the calibration command reveals the offsets in the inspector; Export PDF writes those same
    // sheets; nothing of the book, its drafts or its history changes.
    [ AvaloniaFact( DisplayName = "Print imposition shows grids, right-bound sides, printer offsets and their warning on the sheet view, reveals the calibration and exports the same sheets" ) ]
    public void PrintImpositionChecks() => PrintSheetCheck( "print-imposition.pdf",
        [
            ( "paper", PrintSettingValue.Of( "A6" ) ),
            ( "sheetPaper", PrintSettingValue.Of( "A4" ) ),
            ( "sheetOrientation", PrintSettingValue.Of( "portrait" ) ),
            ( "hardMargin", PrintSettingValue.Of( 0m ) ),
            ( "imposition", PrintSettingValue.Of( "n-up" ) ),
            ( "cropMarks", PrintSettingValue.Of( true ) )
        ],
        ( studio, preview ) =>
    {
        // A two-by-two grid of A6 pages fills portrait A4: four trims on the side, pages one to four row by row.
        var grid = preview.Artifacts ?? throw new InvalidOperationException( "No print was shown: " + preview.Message );
        var side = preview.ShownUnits.Single();
        Assert.True( grid.Sheets.Problems.IsEmpty && grid.Sheets.Settings.Kind == PrintImpositionKind.Grid && grid.Sheets.Sides[ 0 ].Pages.SequenceEqual( [ 0, 1, 2, 3 ] )
               && side.Guides.Count( guide => guide.Kind == PrintGuideKind.Trim ) == 4 && side.Guides.Count( guide => guide.Kind == PrintGuideKind.Printable ) == 1
               && preview.ThumbnailCount == grid.Sheets.Sides.Length && grid.Sheets.Sides.Length == 2 * grid.Sheets.SheetCount,
            $"The sheet view does not show the grid with a trim for each page: {grid.Sheets.Sides.Length} sides, {side.Guides.Length} guides" );
        SaveCapture( studio, "print-preview-sheet-grid.png" );

        // Bound on the right, each row reads from the right; the trims the view draws follow the pages.
        StatePrint( studio, ( "binding", PrintSettingValue.Of( "right" ) ) );
        Pump( studio.WhenIdleAsync() );
        var mirrored = preview.Artifacts!;
        var placed = PrintPreviewGuides.ForSide( mirrored.Sheets, 0, mirrored.PageWidthMicrometers, mirrored.PageHeightMicrometers ).Pages;
        Assert.True( mirrored.Sheets.Sides[ 0 ].Pages.SequenceEqual( [ 1, 0, 3, 2 ] ) && placed.Single( page => page.Page == 0 ).Trim.Left > placed.Single( page => page.Page == 1 ).Trim.Left
                                                                                && PrintFinishing.Simulate( mirrored.Sheets, mirrored.PageWidthMicrometers, mirrored.PageHeightMicrometers ).Order
                                                                                    .SequenceEqual( Enumerable.Range( 0, mirrored.PageCount ) ),
            "A right-bound grid is not read from the right, or does not finish as the book in order" );

        // The calibration command reveals the front offset in the inspector; an offset that reaches the printer margin is a warning with its numbers, and nothing is shown scaled.
        SelectRibbonPage( studio, StudioRibbonTab.PrintOutput );
        var panel = studio.PrintSettings;
        var revealed = panel.Profile;
        Execute( studio, "print-printer-offsets" );
        Assert.True( panel.ShownCategory == PrintSettingCategory.SheetAndBinding && panel.Editor( "frontOffsetX" ) is NumericUpDown && panel.Editor( "backOffsetY" ) is NumericUpDown && panel.Profile == revealed,
            "The calibration command did not reveal the printer offsets" );
        StatePrint( studio, ( "frontOffsetX", PrintSettingValue.Of( 1m ) ) );
        Pump( studio.WhenIdleAsync() );
        var reaching = preview.Artifacts!;
        Assert.True( reaching.Sheets.Problems.SequenceEqual( [ PrintImpositionProblem.OffsetsLeavePrintableArea ] ) && reaching.SheetsPdf.IsEmpty && preview.ShownUnits.Count == 0
               && preview.Message == UiText.Format( PrintSetupText.PrintPreviewOffsetsLeavePrintableArea, 212, 296, 210, 297 ),
            "Offsets into the printer margin were not a warning with their numbers: " + preview.Message );

        // With a printer margin of 5 mm on A3 the offset fits: the printed side moves by it, and Export PDF writes the same sheets.
        StatePrint( studio, ( "sheetPaper", PrintSettingValue.Of( "A3" ) ), ( "hardMargin", PrintSettingValue.Of( 5m ) ), ( "bleed", PrintSettingValue.Of( 3m ) ) );
        ShowPrintedSheets( studio );
        var shifted = preview.Artifacts!;
        var unshifted = shifted.Sheets with
        {
            Settings = shifted.Sheets.Settings with
            {
                Offsets = default
            }
        };
        Assert.True( shifted.Sheets.Problems.IsEmpty && preview.ShownUnits.Count == 1
               && PrintPreviewGuides.ForSide( shifted.Sheets, 0, shifted.PageWidthMicrometers, shifted.PageHeightMicrometers ).Pages[ 0 ].Trim.Left
               == PrintPreviewGuides.ForSide( unshifted, 0, shifted.PageWidthMicrometers, shifted.PageHeightMicrometers ).Pages[ 0 ].Trim.Left + 1_000,
            "The sheet view does not show the side moved by its printer offset" );
        SaveCapture( studio, "print-preview-sheet-grid-calibrated.png" );
    } );

    // Issue #419 ("actual size/fit policy", "no undocumented scaling", "blank padding", "signature remainders", "preview
    // sheet sides and page mapping", "keep normal sequential PDF option independent", "Preserve book and print profile
    // history"): two A5 pages do not stand on landscape A4 at their own size, which the sheet view explains. The inspector's
    // field is the one way to have them scaled: then the view shows the sides and states what the sheets add or change. One
    // undo brings the refusal back and a redo the sides, which Export PDF writes; the pages, the book and its drafts never
    // change.
    [ AvaloniaFact( DisplayName = "Print sheets scale their pages only for a profile set to fit them, state the scale, blank positions and short last signature, and one undo returns to actual size" ) ]
    public void PrintSheetScalingChecks() => PrintSheetCheck( "print-fitted-sheets.pdf",
        [ ( "paper", PrintSettingValue.Of( "A5" ) ), ( "imposition", PrintSettingValue.Of( "signature-16" ) ) ],
        ( studio, preview ) =>
    {
        var refusal = UiText.Format( PrintSetupText.PrintPreviewPagesDoNotFitSheet, 296, 210, 291, 204 );
        var pages = preview.Artifacts!.PagesPdf;
        Assert.True( preview.Message == refusal && preview.SheetText.Length == 0, "Pages that do not fit their sheet at actual size were not refused with their numbers: " + preview.Message );

        SelectRibbonPage( studio, StudioRibbonTab.PrintOutput );
        var panel = studio.PrintSettings;
        Execute( studio, "print-sheet-settings" );
        panel.Reveal( PrintSettingCategory.SheetAndBinding, "sheetScale" );
        var field = panel.Editor( "sheetScale" ) as ComboBox ?? throw new InvalidOperationException( "The inspector has no field for the page size on the sheet" );
        Assert.True( field is { SelectedItem: ViewChoice<string> { Value: "actual-size" }, Items.Count: 2 }, "The page size on the sheet does not start at actual size with fit as its alternative" );
        field.SelectedItem = field.Items.OfType<ViewChoice<string>>().Single( choice => choice.Value == "fit" );
        ShowPrintedSheets( studio );
        var fitted = preview.Artifacts!;
        Assert.True( fitted.Sheets.Problems.IsEmpty && fitted.Sheets.Scale == new PrintSheetScale( 204_000, 210_000 ) && preview is { Message: null, ShownUnits.Count: 1 },
            "The profile set to fit did not show the sheets with their pages scaled: " + preview.Message );
        Assert.True( preview.SheetText.StartsWith( UiText.Format( PrintSetupText.PrintSheetScaled, 97.14m ), StringComparison.Ordinal ) && preview.SheetText == string.Join( " ", PrintProblemText.SheetFacts( fitted ) )
               && fitted.Sheets.SignatureRemainder( fitted.PageCount ) is > 0 && preview.ProblemText.Length == 0,
            "The sheet view does not state what the sheets change or add: " + preview.SheetText );
        SaveCapture( studio, "print-preview-sheets-fitted.png" );
        Assert.True( fitted.PagesPdf.SequenceEqual( pages ), "Fitting the sheets changed the pages of the book" );

        Assert.True( panel.UndoChange(), "The page size on the sheet left no undo step" );
        Pump( studio.WhenIdleAsync() );
        Assert.True( preview.Message == refusal && !PrintProfiles.States( panel.Profile, "sheetScale" ), "One undo did not return to actual size: " + preview.Message );
        Assert.True( panel.RedoChange(), "The undone page size on the sheet could not be repeated" );
        ShowPrintedSheets( studio );
    } );
}
