using PeachDrawing.PDF;
using Vipl.BookProof.Print;

namespace Vipl.BookProof.App.Tests;

public sealed partial class PrintChecks
{
    // Issue #445 (paper and device pickers), from 09ffab34: the page setup capture. Issue #444 (findings in the inspector)
    // gives its print inspector rendering one owner with the findings capture; what it renders is unchanged.
    internal void CapturePrintPageSetup( GuiCaptureReport report ) => CapturePrintInspector( report,
        "print-page-setup",
        studio => Execute( studio, "print-paper" ),
        studio =>
        {
            studio.PrintSettings.Reveal( PrintSettingCategory.PageSetup );
            studio.PrintSettings.PaperPickerOf( "paper" )!.Root.BringIntoView();
        } );

    // Issue #416 ("make user presets editable"; "preview diagrams and actual page screenshots"): the margins of the inspector as
    // custom inside and outside edges beside the page whose text area they set, rendered for review in every theme.
    internal void CapturePrintMargins( GuiCaptureReport report ) => CapturePrintInspector( report,
        "print-margin-picker",
        studio =>
        {
            Execute( studio, "print-margins" );
            StatePrint( studio, ( PrintMargins.SettingKey, PrintSettingValue.Of( PrintMargins.Custom( 20_000, 30_000, 25_000, 15_000, true ) ) ) );
        },
        studio =>
        {
            studio.PrintSettings.Reveal( PrintSettingCategory.PageSetup, PrintMargins.SettingKey, false );
            CheckPrintFieldLabelsFit( studio, PrintSettingCategory.PageSetup );
        } );

    // Issue #416 ("visual diagrams, exact values, current selection"): the V17 margin menu, opened from the ribbon, rendered in
    // every theme and once from the folded group of a narrow window.
    internal void CapturePrintMarginGallery( GuiCaptureReport report ) => CapturePrintMenu( report,
        ( studio, name, capture ) =>
        {
            capture( TopLevel.GetTopLevel( OpenPrintMargins( studio ) )!, "print-margin-presets-" + name );
            ClosePrintMenu( studio, "print-margins" );
        } );

    // Issue #415 ("screenshot of compact menu and full catalog"): the size menu with a favorite and the size used last, which
    // is the current one and a person's own, and the paper catalog at that size, at a search and at a search that finds
    // nothing, rendered in every theme and in a narrow window; also narrowed to the papers of a printer ("printer-supported
    // filtering"), one that answers without a device.
    internal void CapturePrintPaper( GuiCaptureReport report ) => CapturePrintMenu( report,
        ( studio, name, capture ) =>
        {
            capture( TopLevel.GetTopLevel( OpenPaperMenu( studio ) )!, "print-paper-sizes-" + name );
            ClosePrintMenu( studio, "print-paper" );
            foreach ( var search in new[] { "", "b5", "foolscap" } )
            {
                var dialog = OpenPaperCatalog( studio, PrintSetupText.PaperMenuMore );
                if ( name == "narrow" )
                {
                    ( dialog.Width, dialog.Height ) = ( dialog.MinWidth, dialog.MinHeight );
                }

                ViewOf<PaperCatalogDialog>( dialog ).Search.Text = search;
                Dispatcher.UIThread.RunJobs();
                dialog.UpdateLayout();
                capture( dialog, "print-paper-catalog-" + ( search.Length == 0 ? "own-" : search + "-" ) + name );
                dialog.Close();
                Pump( studio.WhenIdleAsync() );
            }

            using DialogViewWindow narrowed = new( new PaperCatalogDialog( new(
                PrintSettingRegistry.Find( "paper" )!,
                new( PaperCatalog.Find( "A5" )!, false ),
                PaperUnit.Millimeter,
                new PaperFavorites( Path.Combine( TempDirectory, PaperFavorites.SettingsFileName ) ),
                new SamplePrinters(),
                PaperCatalogStart.Search ) ) );
            narrowed.Show( studio );
            Dispatcher.UIThread.RunJobs();
            if ( name == "narrow" )
            {
                ( narrowed.Width, narrowed.Height ) = ( narrowed.MinWidth, narrowed.MinHeight );
            }

            ViewOf<PaperCatalogDialog>( narrowed ).Printers.SelectedIndex = 1;
            Dispatcher.UIThread.RunJobs();
            narrowed.UpdateLayout();
            Assert.Equal( [ "A4" ], ViewOf<PaperCatalogDialog>( narrowed ).Listed );
            capture( narrowed, "print-paper-catalog-printer-" + name );
            narrowed.Close();
        },
        studio =>
        {
            var dialog = OpenPaperCatalog( studio, PrintSetupText.PaperMenuCustom );
            var catalog = ViewOf<PaperCatalogDialog>( dialog );
            catalog.Search.Text = "JIS B5";
            Dispatcher.UIThread.RunJobs();
            catalog.Favorite.IsChecked = true;
            ( catalog.CustomWidth.Value, catalog.CustomHeight.Value ) = ( 170, 240 );
            InvokeTextDialogButton( dialog, PrintSetupText.PaperPickerApplyCustom, studio.WhenIdleAsync() );
        } );

    /// <summary>Renders what a menu of the print ribbon opens in each application theme, and once from the folded group of a narrow window.</summary>
    private void CapturePrintMenu( GuiCaptureReport report, Action<StudioWindow, string, Action<TopLevel, string>> capture, Action<StudioWindow>? prepare = null )
    {
        var studio = OpenDemoDesign();
        Execute( studio, "workspace-print" );
        prepare?.Invoke( studio );
        foreach ( var ( theme, _ ) in ShowEachCaptureTheme( studio ) )
        {
            Capture( theme, 1440 );
        }

        Capture( "narrow", 480 );
        studio.CloseTestSession();
        return;

        void Capture( string name, double width )
        {
            ResizeStudio( studio, width );
            SettlePrintPreview( studio );
            capture( studio, name, ( shown, file ) => report.Add( shown, file, "popup-or-dialog", StudioAppearance.Current.ToString().ToLowerInvariant() ) );
        }
    }

    // Issue #444 (findings in the inspector): the list of a profile's refused values and unknown fields, with a refused
    // value selected and its field showing the value it refused, is rendered for review in every theme.
    internal void CapturePrintProfileFindings( GuiCaptureReport report ) => CapturePrintInspector( report,
        "print-profile-findings",
        studio =>
        {
            Execute( studio, "print-inspector" );
            studio.PrintSettings.Change( PrintProfileFile.Parse( RefusedPrintProfile ), PrintSetupText.PrintProfileImport );
        },
        studio =>
        {
            var findings = studio.PrintSettings.Findings;
            findings.List.SelectedIndex = 1;
            findings.Root.BringIntoView();
            Assert.True( findings.List.IsEffectivelyVisible, "The print profile findings must be visible in the capture" );
        } );

    // Issue #587 (effective computed preview; GUI captures): the paragraph fields with a stated minimum line height and a
    // blank line between paragraphs, each with the line that says what the print makes of it, rendered for review in every theme.
    internal void CapturePrintParagraphPreview( GuiCaptureReport report ) => CapturePrintInspector( report,
        "print-paragraph-preview",
        PreparePrintParagraphPreview,
        studio =>
        {
            studio.PrintSettings.Reveal( PrintSettingCategory.Paragraphs, "leading", false );
            CheckPrintFieldLabelsFit( studio, PrintSettingCategory.Paragraphs );
        } );

    // Issue #689 (transferred from #587: the label "Exact line height (0 = automatic)" is cut off at the default inspector
    // width): every field label of the category wraps within the inspector at the capture width, so none is cut off. The
    // capture report did not count that label as clipped, so the check measures each label's text against its own width.
    private static void CheckPrintFieldLabelsFit( StudioWindow studio, PrintSettingCategory category )
    {
        Dispatcher.UIThread.RunJobs();
        studio.UpdateLayout();
        var labels = PrintSettingRegistry.All
            .Where( definition => definition.Category == category )
            .Select( definition => studio.PrintSettings.Editor( definition.Key )?.Parent?.Parent )
            .OfType<StackPanel>()
            .Select( field => field.Children[ 0 ] )
            .OfType<TextBlock>()
            .ToList();
        CheckNotCutOff( labels, "Print field labels are cut off at the inspector width" );
    }

    /// <summary>Opens the paragraph settings and states a minimum line height and a blank line between paragraphs, as one inspector change.</summary>
    private static void PreparePrintParagraphPreview( StudioWindow studio )
    {
        Execute( studio, "print-paragraph-settings" );
        var profile = PrintProfiles.Edit( PrintProfiles.Edit( studio.PrintSettings.Profile, "minLeading", PrintSettingValue.Of( 160m ) ), "blankLine", PrintSettingValue.Of( true ) );
        studio.PrintSettings.Change( profile, PrintSetupText.PrintProfileImport );
    }

    // Issue #587 (effective computed preview; GUI captures): the spacing fields of the same profile, where the blank line
    // says the space it puts between paragraphs and the stated space after says that the print does not use it meanwhile.
    internal void CapturePrintSpacingPreview( GuiCaptureReport report ) => CapturePrintInspector( report,
        "print-spacing-preview",
        PreparePrintParagraphPreview,
        studio => studio.PrintSettings.Reveal( PrintSettingCategory.Paragraphs, "blankLineSize", false ) );

    // Issue #592 ("installed font enumeration/selector"; "native GUI/captures"): the font fields with a stated body font that
    // is not installed, so the field shows the print's warning beneath it, rendered for review in every theme.
    internal void CapturePrintFontFamilies( GuiCaptureReport report ) => CapturePrintInspector( report,
        "print-font-families",
        studio =>
        {
            Execute( studio, "print-font-options" );
            studio.PrintSettings.Change( PrintProfiles.Edit( studio.PrintSettings.Profile, "font", PrintSettingValue.Of( "Nepostojeća familija 592" ) ), PrintSetupText.PrintProfileImport );
        },
        studio => studio.PrintSettings.Reveal( PrintSettingCategory.Fonts, "font", false ) );

    // Issue #590 ("native UI/captures"): the running matter page map as several lines, one of which the print leaves out
    // and lists under the field, rendered for review in every theme.
    internal void CapturePrintPageMap( GuiCaptureReport report ) => CapturePrintInspector( report,
        "print-page-map",
        studio =>
        {
            // TD-78 (#625): a committed inspector change reaches the project profile and the preview, so the map is stated as the
            // field's own edit, with its undo step, instead of being typed into the field to reach them.
            Execute( studio, "print-page-numbering" );
            var map = PrintSettingRegistry.Find( "pageMap" )!;
            studio.PrintSettings.Change( PrintProfiles.Edit( studio.PrintSettings.Profile, map.Key, PrintSettingValue.Of( "1- = i\nodd header = {title}\nalign = outside\nblank footr = {page}" ) ),
                UiText.Format( PrintSetupText.PrintSettingsChangeField, PrintSettingText.Label( map ) ),
                map.Key );
        },
        studio =>
        {
            // The field after the map is brought into view, so the problem listed under the map shows above it.
            studio.PrintSettings.Reveal( PrintSettingCategory.RunningMatter, "footnotePlacement", false );
            Assert.True( studio.PrintSettings.ProblemsOf( "pageMap" ) is not null, "The page map capture must show the statement the print leaves out" );
            Dispatcher.UIThread.RunJobs();
            SettlePrintPreview( studio );
            Assert.True( studio.PrintPreview.Artifacts is { } shown && PdfPageSource.Open( [ .. shown.PagesPdf ] ).GetPageLabels() is [ "i", .. ],
                "The preview of the page map capture does not show the labels of the map" );
        } );

    // Issue #689 (transferred from #594: "No captures"; #594 "collected-note headings ... native GUI/captures"): the
    // footnote fields with the notes collected behind the chapter, counted on through the book under a Serbian Cyrillic
    // heading, rendered for review in every theme beside the print whose notes page carries that heading and the note.
    internal void CapturePrintCollectedNotes( GuiCaptureReport report ) => CapturePrintInspector( report,
        "print-collected-notes",
        studio =>
        {
            Execute( studio, "print-footnotes" );
            var profile = PrintProfiles.Edit( studio.PrintSettings.Profile, "footnotePlacement", PrintSettingValue.Of( "end-of-chapter" ) );
            profile = PrintProfiles.Edit( profile, "footnoteNumbering", PrintSettingValue.Of( "continuous" ) );
            studio.PrintSettings.Change( PrintProfiles.Edit( profile, PrintNoteSettings.TitleKey, PrintSettingValue.Of( "Напомене" ) ), PrintSetupText.PrintProfileImport );
        },
        studio =>
        {
            studio.PrintSettings.Reveal( PrintSettingCategory.RunningMatter, PrintNoteSettings.TitleKey, false );
            Dispatcher.UIThread.RunJobs();
            SettlePrintPreview( studio );
            var pdf = PdfPageSource.Open( [ .. studio.PrintPreview.Artifacts!.PagesPdf ] );
            var notesPage = Enumerable.Range( 0, pdf.PageCount ).LastOrDefault( page => pdf.GetText( page ).Text.Contains( "Напомене", StringComparison.Ordinal ), - 1 );
            Assert.True( notesPage >= 0 && pdf.GetText( notesPage ).Text.Contains( "A footnote may be relocated", StringComparison.Ordinal ),
                "The print of the collected notes capture has no page with the heading and the note" );
            while ( studio.PrintPreview.SelectedThumbnail < notesPage )
            {
                Execute( studio, "print-next-page" );
                Dispatcher.UIThread.RunJobs();
            }

            SettlePrintPreview( studio );
        } );

    // Issue #591 ("Record owner visual approval of existing and new captures per #399"): Before and after is rendered with
    // the print of a synthetic Original beside the print of its longer, reworded Revision, at one page in every theme and
    // every capture width, and as facing spreads of the first changed page, so a person can review the comparison.
    internal void CapturePrintComparison( GuiCaptureReport report )
    {
        var studio = OpenBooks( PrintComparisonBook( 20 ), PrintComparisonBook( 30, revisedFrom: 10 ) );
        ResizeStudio( studio, 1440 );
        Execute( studio, "workspace-print", "print-compare" );
        SelectRibbonPage( studio, StudioRibbonTab.Typesetting );
        CapturePanelAtWidths( report, studio, "print-compare", () =>
        {
            SettlePrintPreview( studio );
            Assert.True( studio.PrintPreview.Comparing, "The print comparison did not show both prints before the capture: " + studio.PrintPreview.BeforeNote );
        } );

        ResizeStudio( studio, 1440 );
        Execute( studio, "theme-light", "print-view-facing" );
        while ( studio.PrintPreview.View.Page < studio.PrintPreview.Before!.Pages.ChangedPages[ 0 ] )
        {
            Execute( studio, "print-next-page" );
        }

        SettlePrintPreview( studio );
        report.Add( studio, "print-compare-facing-light-normal", "panel", "light" );
    }

    // Issue #419 ("actual size/fit policy"; "actual preview evidence"): the sheet view of a signature whose A5 pages are set to
    // fit landscape A4, with the line that states their scale and the short last signature, beside the inspector field that
    // sets it, rendered for review in every theme.
    internal void CapturePrintFittedSheets( GuiCaptureReport report ) => CapturePrintInspector( report,
        "print-fitted-sheets",
        studio =>
        {
            StatePrint( studio, ( "paper", PrintSettingValue.Of( "A5" ) ), ( "imposition", PrintSettingValue.Of( "signature-16" ) ), ( "sheetScale", PrintSettingValue.Of( "fit" ) ) );
            SelectRibbonPage( studio, StudioRibbonTab.PrintOutput );
            Execute( studio, "print-sheet-settings", "print-view-sheet" );
        },
        studio =>
        {
            studio.PrintSettings.Reveal( PrintSettingCategory.SheetAndBinding, "sheetScale", false );
            CheckPrintFieldLabelsFit( studio, PrintSettingCategory.SheetAndBinding );
            SettlePrintPreview( studio );
            Assert.True( studio.PrintPreview.ShownUnits.Count > 0 && studio.PrintPreview.SheetText.Length > 0, "The fitted sheets capture shows no sheet or does not state its scale: " + studio.PrintPreview.Message );
        } );

    /// <summary>
    /// Renders the print settings inspector in the Print workspace in every theme: <paramref name="prepare"/> runs once,
    /// <paramref name="show"/> before each capture. The book is the demo book, whose print is one page, unless <paramref name="open"/> opens another.
    /// </summary>
    private void CapturePrintInspector( GuiCaptureReport report, string name, Action<StudioWindow> prepare, Action<StudioWindow> show, Func<StudioWindow>? open = null )
    {
        var studio = ( open ?? OpenDemoDesign )();
        Execute( studio, "workspace-print" );
        prepare( studio );
        foreach ( var ( theme, _ ) in ShowEachCaptureTheme( studio ) )
        {
            show( studio );
            Dispatcher.UIThread.RunJobs();
            studio.UpdateLayout();
            SettlePrintPreview( studio );
            report.Add( studio, name + "-" + theme, "inspector", theme );
        }
    }
}
