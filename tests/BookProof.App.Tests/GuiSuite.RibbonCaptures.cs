using System.Runtime.CompilerServices;
using Avalonia.Automation;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using PeachDrawing.PDF;
using Vipl.BookProof.Formatting.Localization;
using Vipl.BookProof.Print;
using Vipl.BookProof.Ribbon.Rendering;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    // #649: host the same dialog in the shared view adapter and retain the original interaction and layout checks.
    /// <summary>Ribbon widths that exercise the collapsed, default and fully expanded group layouts.</summary>
    private static readonly ( string Name, double Width )[] CaptureWidths = [ ( "narrow", 1040 ), ( "normal", 1440 ), ( "wide", 1920 ) ];

    private GuiCaptureReport? _captureReport;

    internal int RenderRibbonCaptures( string output )
    {
        Directory.CreateDirectory( output );
        CaptureRibbonSurfaces( output );
        return _failed == 0 ? 0 : 1;
    }

    /// <summary>Renders the documented surfaces and every ribbon tab with a manifest and control reports.</summary>
    internal int RenderGuiCaptures( string output )
    {
        _captureReport = new( output );
        CaptureRibbonSurfaces( output );
        CaptureRibbonTabs();
        CaptureReferenceImport();
        CaptureCitationInsertion();
        CaptureZoteroWebConnection();
        CaptureSourceCoordinates();
        CaptureReferenceLocators();
        CaptureReferenceInlineMarkers();
        CaptureEditionComparison();
        CapturePrintPageSetup();
        CapturePrintColumns();
        CapturePrintMargins();
        CapturePrintMarginGallery();
        CapturePrintPaper();
        CaptureTransformRules();
        CaptureTextNormalization();
        CaptureOcrHeuristics();
        CaptureStructureReview();
        CapturePrintProfileFindings();
        CapturePrintParagraphPreview();
        CapturePrintSpacingPreview();
        CapturePrintFontFamilies();
        CapturePrintCoverPreview();
        CapturePrintPageMap();
        CapturePrintCollectedNotes();
        CapturePrintFittedSheets();
        CapturePrintComparison();
        CaptureProofingFindings();
        CaptureAccessibilityProblems();
        CaptureCitationStyle();
        CaptureBibliography();
        CaptureBibliographySettings();
        CaptureCitationRefresh();
        _captureReport.Save();
        return _failed == 0 ? 0 : 1;
    }

    // Issue #602: show native audit and validation rows together across the supported dock widths and themes.
    private void CaptureAccessibilityProblems() => Test( "The shared Problems table renders accessibility and validation rows across themes and widths",
        () =>
    {
        var report = _captureReport ?? throw new InvalidOperationException( "Problems captures need a capture report." );
        var studio = OpenAccessibilityProblems();
        CapturePanelAtWidths( report, studio, "accessibility-problems", studio.UpdateLayout );
        studio.CloseTestSession();
    } );

    private static void CapturePanelAtWidths( GuiCaptureReport report, StudioWindow studio, string name, Action prepare )
    {
        foreach ( var ( theme, _ ) in ShowEachCaptureTheme( studio ) )
        {
            foreach ( var ( size, width ) in CaptureWidths )
            {
                ResizeStudio( studio, width );
                Dispatcher.UIThread.RunJobs();
                prepare();
                report.Add( studio, name + "-" + theme + "-" + size, "panel", theme );
            }
        }
    }

    private void CaptureReferenceImport() => Test( "The reference import preview renders at the documented workspace widths and themes",
        () =>
    {
        var report = _captureReport ?? throw new InvalidOperationException( "Reference import captures need a capture report." );
        var studio = OpenRevision( LinkBook() );
        var path = Path.Combine( TempDirectory, "references.bib" );
        File.WriteAllText( path, """
            @book{reading, author={Žić, Ana}, title={O čitanju}, year=2024}
            @article{catalog, title={Bibliografski katalog}}
            @article{catalog, title={Časopis za jezik}}
            """ );
        studio.Files.Pick = ( _, _ ) => Task.FromResult<string?>( path );
        foreach ( var ( theme, _ ) in ShowEachCaptureTheme( studio ) )
        {
            foreach ( var ( size, width ) in CaptureWidths )
            {
                ResizeStudio( studio, width );
                var ( dialog, importing ) = OpenViewDialog<ReferenceImportDialog>( studio, "import-references" );
                SelectScope( dialog, ReferenceUiText.ReferenceImportProject );
                Dispatcher.UIThread.RunJobs();
                dialog.UpdateLayout();
                report.Add( dialog, "reference-import-" + theme + "-" + size, "popup-or-dialog", theme );
                InvokeTextDialogButton( dialog, ControlsText.Cancel, importing );
            }
        }
        studio.CloseTestSession();
    } );

    // Issue #385 (native dialog, truthful state, localized and keyboard accessible): the key dialog is rendered in every
    // application theme after the API refused a key, so its masked field, its refusal and its storage note can be reviewed.
    private void CaptureZoteroWebConnection() => Test( "The Zotero web API connection dialog renders a refused key in each application theme",
        () =>
    {
        var report = _captureReport ?? throw new InvalidOperationException( "Zotero web captures need a capture report." );
        var studio = OpenRevision( Sample( "revision.epub" ) );
        ScriptedZoteroWeb.State = ScriptedZoteroWeb.Answer.Library;
        foreach ( var ( theme, _ ) in ShowEachCaptureTheme( studio ) )
        {
            var ( command, dialog ) = OpenZoteroWebConnection( studio );
            EnterZoteroWebKey( dialog, "Wrong000000000000000000A" );
            dialog.UpdateLayout();
            report.Add( dialog, "zotero-web-connection-" + theme, "popup-or-dialog", theme );
            dialog.Close();
            Pump( command );
        }

        studio.CloseTestSession();
    } );

    // Issue #445 (paper and device pickers), from 09ffab34: the page setup capture. Issue #444 (findings in the inspector)
    // gives its print inspector rendering one owner with the findings capture; what it renders is unchanged.
    private void CapturePrintPageSetup() => CapturePrintInspector( "The print inspector's page setup with its paper and device pickers renders in each application theme",
        "print-page-setup",
        studio => Execute( studio, "print-paper" ),
        studio =>
        {
            studio.PrintSettings.Reveal( PrintSettingCategory.PageSetup );
            studio.PrintSettings.PaperPickerOf( "paper" )!.Root.BringIntoView();
        } );

    // Issue #416 ("make user presets editable"; "preview diagrams and actual page screenshots"): the margins of the inspector as
    // custom inside and outside edges beside the page whose text area they set, rendered for review in every theme.
    private void CapturePrintMargins() => CapturePrintInspector( "The print inspector's margin presets and editable edges render beside the page they set in each application theme",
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
    private void CapturePrintMarginGallery() => CapturePrintMenu( "The ribbon's margin presets render with their sketches and exact edges in each application theme and in a narrow window",
        ( studio, name, report ) =>
        {
            report( TopLevel.GetTopLevel( OpenPrintMargins( studio ) )!, "print-margin-presets-" + name );
            ClosePrintMenu( studio, "print-margins" );
        } );

    // Issue #415 ("screenshot of compact menu and full catalog"): the size menu with a favorite and the size used last, which
    // is the current one and a person's own, and the paper catalog at that size, at a search and at a search that finds
    // nothing, rendered in every theme and in a narrow window.
    private void CapturePrintPaper() => CapturePrintMenu( "The ribbon's size menu and the paper catalog render in each application theme and in a narrow window",
        ( studio, name, report ) =>
        {
            report( TopLevel.GetTopLevel( OpenPaperMenu( studio ) )!, "print-paper-sizes-" + name );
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
                report( dialog, "print-paper-catalog-" + ( search.Length == 0 ? "own-" : search + "-" ) + name );
                dialog.Close();
                Pump( studio.WhenIdleAsync() );
            }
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
    private void CapturePrintMenu( string description, Action<StudioWindow, string, Action<TopLevel, string>> capture, Action<StudioWindow>? prepare = null ) => Test( description,
        () =>
    {
        var report = _captureReport ?? throw new InvalidOperationException( "Captures of the print menus need a capture report." );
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
    } );

    // Issue #444 (findings in the inspector): the list of a profile's refused values and unknown fields, with a refused
    // value selected and its field showing the value it refused, is rendered for review in every theme.
    private void CapturePrintProfileFindings() => CapturePrintInspector( "The print inspector's profile findings with a refused value selected render in each application theme",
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
            Check( findings.List.IsEffectivelyVisible, "The print profile findings must be visible in the capture" );
        } );

    // Issue #587 (effective computed preview; GUI captures): the paragraph fields with a stated minimum line height and a
    // blank line between paragraphs, each with the line that says what the print makes of it, rendered for review in every theme.
    private void CapturePrintParagraphPreview() => CapturePrintInspector( "The print inspector's paragraph fields with their computed line height and spacing render in each application theme",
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

    /// <summary>Checks that there are labels and that each shows its whole text, wrapped where it is wider than the panel.</summary>
    private static void CheckNotCutOff( IReadOnlyCollection<TextBlock> labels, string message )
    {
        var cut = labels.Where( label => label.TextLayout.WidthIncludingTrailingWhitespace > label.Bounds.Width + 0.5 ).Select( label => label.Text ).ToList();
        Check( labels.Count > 0 && cut.Count == 0, message + ": " + string.Join( " | ", cut ) );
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
    private void CapturePrintSpacingPreview() => CapturePrintInspector( "The print inspector's paragraph spacing fields with the blank line's computed effect render in each application theme",
        "print-spacing-preview",
        PreparePrintParagraphPreview,
        studio => studio.PrintSettings.Reveal( PrintSettingCategory.Paragraphs, "blankLineSize", false ) );

    // Issue #592 ("installed font enumeration/selector"; "native GUI/captures"): the font fields with a stated body font that
    // is not installed, so the field shows the print's warning beneath it, rendered for review in every theme.
    private void CapturePrintFontFamilies() => CapturePrintInspector( "The print inspector's font fields with a stated family that is not installed render in each application theme",
        "print-font-families",
        studio =>
        {
            Execute( studio, "print-font-options" );
            studio.PrintSettings.Change( PrintProfiles.Edit( studio.PrintSettings.Profile, "font", PrintSettingValue.Of( "Nepostojeća familija 592" ) ), PrintSetupText.PrintProfileImport );
        },
        studio => studio.PrintSettings.Reveal( PrintSettingCategory.Fonts, "font", false ) );

    // Issue #590 ("native UI/captures"): the running matter page map as several lines, one of which the print leaves out
    // and lists under the field, rendered for review in every theme.
    private void CapturePrintPageMap() => CapturePrintInspector( "The print inspector's running matter page map with a statement it leaves out renders in each application theme",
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
            Check( studio.PrintSettings.ProblemsOf( "pageMap" ) is not null, "The page map capture must show the statement the print leaves out" );
            Dispatcher.UIThread.RunJobs();
            SettlePrintPreview( studio );
            Check( studio.PrintPreview.Artifacts is { } shown && PdfPageSource.Open( [ .. shown.PagesPdf ] ).GetPageLabels() is [ "i", .. ],
                "The preview of the page map capture does not show the labels of the map" );
        } );

    // Issue #689 (transferred from #594: "No captures"; #594 "collected-note headings ... native GUI/captures"): the
    // footnote fields with the notes collected behind the chapter, counted on through the book under a Serbian Cyrillic
    // heading, rendered for review in every theme beside the print whose notes page carries that heading and the note.
    private void CapturePrintCollectedNotes() => CapturePrintInspector( "The print inspector's footnote fields with collected notes under a localized heading render in each application theme",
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
            Check( notesPage >= 0 && pdf.GetText( notesPage ).Text.Contains( "A footnote may be relocated", StringComparison.Ordinal ),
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
    private void CapturePrintComparison() => Test( "Before and after renders the print of the Original beside the print of the Revision in each application theme and width",
        () =>
    {
        var report = _captureReport ?? throw new InvalidOperationException( "Print comparison captures need a capture report." );
        var studio = OpenBooks( PrintComparisonBook( 20 ), PrintComparisonBook( 30, revisedFrom: 10 ) );
        ResizeStudio( studio, 1440 );
        Execute( studio, "workspace-print", "print-compare" );
        SelectRibbonPage( studio, StudioRibbonTab.Typesetting );
        CapturePanelAtWidths( report, studio, "print-compare", () =>
        {
            SettlePrintPreview( studio );
            Check( studio.PrintPreview.Comparing, "The print comparison did not show both prints before the capture: " + studio.PrintPreview.BeforeNote );
        } );

        ResizeStudio( studio, 1440 );
        Execute( studio, "theme-light", "print-view-facing" );
        while ( studio.PrintPreview.View.Page < studio.PrintPreview.Before!.Pages.ChangedPages[ 0 ] )
        {
            Execute( studio, "print-next-page" );
        }

        SettlePrintPreview( studio );
        report.Add( studio, "print-compare-facing-light-normal", "panel", "light" );
        studio.CloseTestSession();
    } );

    // Issue #419 ("actual size/fit policy"; "actual preview evidence"): the sheet view of a signature whose A5 pages are set to
    // fit landscape A4, with the line that states their scale and the short last signature, beside the inspector field that
    // sets it, rendered for review in every theme.
    private void CapturePrintFittedSheets() => CapturePrintInspector( "The print sheet view with pages set to fit their sheet states their scale beside the inspector's field in each application theme",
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
            Check( studio.PrintPreview.ShownUnits.Count > 0 && studio.PrintPreview.SheetText.Length > 0, "The fitted sheets capture shows no sheet or does not state its scale: " + studio.PrintPreview.Message );
        } );

    /// <summary>
    /// Renders the print settings inspector of the demo book in the Print workspace in every theme: <paramref name="prepare"/>
    /// runs once, <paramref name="show"/> before each capture.
    /// </summary>
    private void CapturePrintInspector( string description, string name, Action<StudioWindow> prepare, Action<StudioWindow> show ) => Test( description,
        () =>
    {
        var report = _captureReport ?? throw new InvalidOperationException( "Print settings captures need a capture report." );
        var studio = OpenDemoDesign();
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

        studio.CloseTestSession();
    } );

    // Issue #454 (actual screenshots per #399): the text transform rule editor is rendered in every application theme after a
    // dry run of ordered rules over Serbian Cyrillic and Latin text, with one change rejected and the selected change compared
    // in its source, so a person can review the rule list, the editor, the changes and the compare.
    private void CaptureTransformRules() => Test( "The text transform rule editor renders a dry run with a rejected change and its compare in each application theme",
        () => CaptureReviewDialog<TransformRulesDialog>( OpenTransformBooks(), "print-add-rule", "transform-rules", DryRunCaptureRules, rejected: 3, selected: 4 ) );

    /// <summary>Enters three ordered rules over Serbian Cyrillic and Latin text and runs their dry run, as the rule editor capture shows it.</summary>
    private static void DryRunCaptureRules( Window dialog )
    {
        EnterTransformRule( dialog, "Crtice", "--", "—" );
        AddTransformRule( dialog, "Razmaci oko crte", @"\s—\s", "\u2009—\u2009", regex: true );
        AddTransformRule( dialog, "Navodnici", "„([^“]*)“", "«$1»", regex: true );
        RunTransformDryRun( dialog );
    }

    // Issue #451 (actual screenshots per #399): the text normalization review is rendered in every application theme after a
    // preview of Serbian Cyrillic to Latin, with one word rejected, the word split by markup compared and the foreign word listed as
    // left as written, so a person can review the options, the changes, the compare and the kept places.
    private void CaptureTextNormalization() => Test( "The text normalization review renders a Cyrillic to Latin preview with a rejected word and its compare in each application theme",
        () => CaptureReviewDialog<TextNormalizationDialog>( OpenNormalizationBooks(), "print-normalize-text", "text-normalization", PreviewCaptureNormalization, rejected: 1, selected: 2 ) );

    /// <summary>Previews Serbian Cyrillic to Latin over the normalization books, as the normalization review capture shows it.</summary>
    private static void PreviewCaptureNormalization( Window dialog )
    {
        Find<ComboBox>( dialog, "NormalizationKind" ).SelectedIndex = ( int ) TextNormalizationKind.CyrillicToLatin;
        RunTransformDryRun( dialog );
    }

    // Issue #452 (actual screenshots per #399): the OCR heuristics review is rendered in every application theme after a preview
    // of four rules over OCR damage in English and Serbian Cyrillic, with one join rejected and the heading proposal compared with
    // its evidence, so a person can review the rules, their tuning and findings, the proposals and the compare.
    private void CaptureOcrHeuristics() => Test( "The OCR heuristics review renders a preview of four rules with a rejected join and a compared heading in each application theme",
        () => CaptureReviewDialog<OcrHeuristicsDialog>( OpenHeuristicBooks(), "print-heuristics", "ocr-heuristics", PreviewFixtureHeuristics, rejected: 2, selected: 3 ) );

    // Issue #453 (actual screenshots per #399): the structure detection review is rendered in every application theme after a
    // preview of chapters with a rule and page break, a scene break, the reading start, the first image and two contents levels
    // over Latin and Cyrillic headings, with the scene break shown in its source, so a person can review the settings, the
    // anchored matches and the source.
    private void CaptureStructureReview() => Test( "The structure detection review renders a preview of anchored matches with a page break shown in its source in each application theme",
        () => CaptureReviewDialog<StructureDetectionDialog>( OpenStructureBooks(), "print-detect-chapters", "structure-detection", EnterFixtureStructure, rejected: null, selected: 4 ) );

    /// <summary>
    /// Renders a review dialog of the Print workspace in each application theme once <paramref name="preview"/> has run its
    /// preview, with one change rejected when the review decides changes and another selected for the compare, and closes the studio.
    /// </summary>
    private void CaptureReviewDialog<TDialog>( StudioWindow studio, string command, string name, Action<Window> preview, int? rejected, int selected )
        where TDialog : DialogView
    {
        var report = _captureReport ?? throw new InvalidOperationException( "Review dialog captures need a capture report." );
        Execute( studio, "workspace-print" );
        foreach ( var ( theme, _ ) in ShowEachCaptureTheme( studio ) )
        {
            var ( dialog, operation ) = OpenViewDialog<TDialog>( studio, command );
            preview( dialog );
            var changes = Find<ListBox>( dialog, "TransformChanges" );
            if ( rejected is { } decided )
            {
                changes.SelectedIndex = decided;
                ClickNamed( dialog, "TransformReject" );
            }

            changes.SelectedIndex = selected;
            CaptureAndCancel( report, dialog, operation, name + "-" + theme, theme );
        }

        studio.CloseTestSession();
    }

    // Issue #446 (the preview beside the revision, laid out in the background), from 5d4d26fc (#442, actual native screenshots):
    // the Print workspace captures waited only for pending UI jobs, so most showed "Preparing the print preview…" and one
    // flipped with timing. A capture now waits for the print the preview asked for and for the images its layout requested.
    /// <summary>
    /// In the Print workspace, waits until the preview shows its print and every page image its current layout asked for,
    /// bounded by <see cref="UiWaitTimeout"/>; elsewhere it does nothing.
    /// </summary>
    private static void SettlePrintPreview( StudioWindow studio )
    {
        if ( studio.State.ActiveWorkspace != WorkspaceKind.Print )
            return;

        var preview = studio.PrintPreview;
        Pump( studio.WhenIdleAsync() );
        // The thumbnails and units of the shown print ask for their images once they are laid out.
        studio.UpdateLayout();
        Pump( preview.ImagesTask );
        Dispatcher.UIThread.RunJobs();
        studio.UpdateLayout();
        Check( preview.Artifacts is not null && preview.Message is null, "The print preview did not show its print before the capture: " + preview.Message );
    }

    private static void CaptureAndCancel( GuiCaptureReport report, Window dialog, Task command, string name, string theme )
    {
        Dispatcher.UIThread.RunJobs();
        dialog.UpdateLayout();
        report.Add( dialog, name, "popup-or-dialog", theme );
        InvokeTextDialogButton( dialog, ControlsText.Cancel, command );
    }

    // Shared by the source coordinate (#607), reference locator (#608) and edition comparison (#609) dialog captures: one owner for
    // opening a prepared dialog in each application theme, settling its layout and recording it, required by the duplicate-code gate
    // (scripts/check_clones.py).
    private static void CaptureDialogInEachTheme( StudioWindow studio, GuiCaptureReport report, string name, Func<Window> open )
    {
        foreach ( var ( theme, _ ) in ShowEachCaptureTheme( studio ) )
        {
            var dialog = open();
            Dispatcher.UIThread.RunJobs();
            dialog.UpdateLayout();
            report.Add( dialog, name + "-" + theme, "popup-or-dialog", theme );
            dialog.Close();
        }
    }

    // Shared by the reference locator (#608) and edition comparison (#609) captures, required by the duplicate-code gate once #609
    // repeated the #608 steps: shows the dialog, writes the searched text, presses the search button and waits for the search to finish.
    private static TDialog ShowSearched<TDialog>( StudioWindow studio, TDialog dialog, string field, string text, string button, Func<Task> searching )
        where TDialog : Window
    {
        dialog.Show( studio );
        Find<TextBox>( dialog, field ).Text = text;
        Find<Button>( dialog, button ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( searching );
        return dialog;
    }

    private static IEnumerable<( string Name, AppearancePreference Preference )> ShowEachCaptureTheme( StudioWindow studio )
    {
        foreach ( var ( command, preference ) in StudioThemes.Choices.Where( choice => choice.Preference != AppearancePreference.System ) )
        {
            Execute( studio, command );
            yield return ( preference.ToString().ToLowerInvariant(), preference );
        }
    }

    /// <summary>The demo book's chapter in the continuous Design view of the Edit workspace.</summary>
    private StudioWindow OpenDemoDesign()
    {
        var studio = StartupDemo();
        Execute( studio, "mode-edit" );
        studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
        Execute( studio, "view-design", "continuous" );
        return studio;
    }

    /// <summary>
    /// Resizes the workspace and shows each visible ribbon tab in turn, laid out before it is yielded. Visibility is read as the
    /// walk proceeds because the adaptive tab strip settles over more than one layout pass.
    /// </summary>
    private static IEnumerable<StudioRibbonTab> ShowEachRibbonTab( StudioWindow studio, double width )
    {
        ResizeStudio( studio, width );
        foreach ( var kind in studio.Ribbon.Items.OfType<TabItem>().Where( tab => tab.IsVisible ).Select( tab => tab.Tag ).OfType<StudioRibbonTab>() )
        {
            SelectRibbonPage( studio, kind );
            Dispatcher.UIThread.RunJobs();
            studio.UpdateLayout();
            yield return kind;
        }
    }

    /// <summary>Every group of every visible ribbon tab at a window width, with the tab it belongs to shown.</summary>
    private static IEnumerable<( StudioRibbonTab Tab, RibbonGroup Group )> RibbonGroupsAt( StudioWindow studio, double width ) =>
        ShowEachRibbonTab( studio, width )
            .SelectMany( _ => ( ( RibbonStrip ) ( ( TabItem ) studio.Ribbon.SelectedItem! ).Content! ).Children.OfType<RibbonGroup>(),
                ( tab, group ) => ( tab, group ) );

    /// <summary>The ribbon tabs the header shows, in its order.</summary>
    private static StudioRibbonTab[] ShownRibbonTabs( StudioWindow studio ) =>
        [ .. studio.Ribbon.Items.OfType<TabItem>().Where( tab => tab.IsVisible ).Select( tab => tab.Tag ).OfType<StudioRibbonTab>() ];

    /// <summary>
    /// Shared by the print ribbon (#442) and Reading ribbon (#441) tests: at one window width, adds to <paramref name="faults"/> each
    /// group of <paramref name="tabs"/> that runs past the ribbon, each chosen control without an accessible name (or tooltip, when
    /// required) and each glyph that two icon commands of a group share, and returns the chosen controls it saw.
    /// </summary>
    private static IEnumerable<Control> RibbonGroupFaultsAt( StudioWindow studio, double width, Func<StudioRibbonTab, bool> tabs, Func<Control, bool> chosen, bool tooltips,
        List<string> faults )
    {
        foreach ( var ( tab, group ) in RibbonGroupsAt( studio, width ).Where( entry => tabs( entry.Tab ) ) )
        {
            var where = $"{tab}/{AutomationProperties.GetName( group )} at {width}";
            var strip = ( RibbonStrip ) group.Parent!;
            if ( group.IsVisible && group.Bounds.Right > strip.Bounds.Width + 0.5 )
            {
                faults.Add( where + " runs past the ribbon" );
            }

            var controls = group.GetLogicalDescendants().OfType<Control>().Where( chosen ).ToArray();
            faults.AddRange( controls.Where( control => string.IsNullOrWhiteSpace( AutomationProperties.GetName( control ) ) || tooltips && ToolTip.GetTip( control ) is null )
                .Select( control => where + ": " + ( control.Tag ?? control.Name ) + " has no accessible name or tooltip" ) );
            faults.AddRange( SharedGlyphs( controls.OfType<Button>().Where( button => button.Classes.Contains( "studio-icon-command" ) ) ).Select( same => where + ": one glyph for " + same ) );
            foreach ( var control in controls )
            {
                yield return control;
            }
        }
    }

    /// <summary>The differently named buttons among <paramref name="buttons"/> that draw the same glyph, one entry per glyph.</summary>
    private static IEnumerable<string> SharedGlyphs( IEnumerable<Button> buttons ) => buttons
        .Select( button => ( Name: AutomationProperties.GetName( button ),
            Glyphs: string.Join( "|", button.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Select( path => RuntimeHelpers.GetHashCode( path.Data ) ) ) ) )
        .Where( entry => entry.Glyphs.Length > 0 )
        .GroupBy( entry => entry.Glyphs )
        .Where( same => same.Select( entry => entry.Name ).Distinct().Count() > 1 )
        .Select( same => string.Join( " = ", same.Select( entry => entry.Name ).Distinct() ) );

    // Issue #470 (shared contextual validation ribbon; real screenshots per #399): the ribbon captures, which render the
    // Compare tab in the comparison workspace since 9745d4b7 (#354, #359), also render the Validation ribbon of Structure,
    // so a person can review it at every width.
    private void CaptureRibbonTabs() => Test( "Every visible ribbon tab renders at narrow, normal and wide widths in each application theme",
        () =>
    {
        var report = _captureReport ?? throw new InvalidOperationException( "Ribbon tab captures need a capture report." );
        var studio = OpenDemoDesign();
        var initial = Snapshot( studio.Session.Project.After! );

        foreach ( var ( theme, preference ) in ShowEachCaptureTheme( studio ) )
        {
            foreach ( var ( size, width ) in CaptureWidths.Where( item => preference == AppearancePreference.Light || item.Name == "normal" ) )
            {
                foreach ( var kind in ShowEachRibbonTab( studio, width ) )
                {
                    report.Add( studio, "ribbon-" + kind.ToString().ToLowerInvariant() + "-" + theme + "-" + size, "ribbon-tab", theme );
                }
            }
        }

        // The contextual Compare tab exists only in the comparison workspace.
        Execute( studio, "theme-light", "two-way" );
        CaptureLightTab( StudioRibbonTab.Compare );
        Execute( studio, "mode-edit" );
        // Issue #470 (shared contextual validation ribbon): the checking workspaces show the Validation ribbon that Edit does not.
        Execute( studio, "workspace-structure" );
        CaptureLightTab( StudioRibbonTab.Validation );
        // Issue #442 (test width 480-1440 DIP, all themes, actual native screenshots): the Print workspace's five ribbons with
        // their compact fields and disabled engine commands, at each width in the light theme and in every theme at the normal width.
        Execute( studio, "workspace-print" );
        foreach ( var tab in PrintRibbonTabs )
        {
            CaptureLightTab( tab );
        }

        foreach ( var ( theme, _ ) in ShowEachCaptureTheme( studio ).Where( shown => shown.Name != "light" ) )
        {
            foreach ( var tab in PrintRibbonTabs )
            {
                CaptureTab( tab, theme, CaptureWidths.Single( item => item.Name == "normal" ) );
            }
        }

        Execute( studio, "theme-light", "workspace-edit" );

        Check( Preserved( studio.Session.Project.After!, initial ) );
        studio.CloseTestSession();
        return;

        void CaptureTab( StudioRibbonTab tab, string theme, ( string Name, double Width ) size )
        {
            ResizeStudio( studio, size.Width );
            SelectRibbonPage( studio, tab );
            Dispatcher.UIThread.RunJobs();
            studio.UpdateLayout();
            SettlePrintPreview( studio );
            report.Add( studio, "ribbon-" + tab.ToString().ToLowerInvariant() + "-" + theme + "-" + size.Name, "ribbon-tab", theme );
        }

        void CaptureLightTab( StudioRibbonTab tab )
        {
            foreach ( var size in CaptureWidths )
            {
                CaptureTab( tab, "light", size );
            }
        }
    } );

    private void CaptureRibbonSurfaces( string? output = null )
    {
        Test( "The live StudioWindow renders the ribbon, galleries, appearance and definition editors",
            () =>
        {
            var studio = OpenDemoDesign();
            ResizeStudio( studio, 1440 );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.SelectParagraph( buffer, 1 );
            var initial = Snapshot( studio.Session.Project.After! );

            foreach ( var ( id, scheme ) in StudioThemes.Choices.Where( choice => choice.Preference != AppearancePreference.System ) )
            {
                Execute( studio, id );
                SelectRibbonPage( studio, StudioRibbonTab.Home );
                Frame( studio, "home-" + scheme.ToString().ToLowerInvariant() );
            }
            Execute( studio, "theme-light", "application-menu" );
            var save = studio.Commands[ "save" ].OfType<Button>().Single( button => !button.Classes.Contains( "studio-icon-command" ) );
            FlyoutFrame( save, "application-menu" );
            KeyStroke( TopLevel.GetTopLevel( save )!, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null );
            var picker = studio.GetVisualDescendants().OfType<Button>().Single( button => button.Classes.Contains( "studio-layout-picker" ) );
            var layouts = ( Flyout ) picker.Flyout!;
            layouts.ShowAt( picker );
            Dispatcher.UIThread.RunJobs();
            FlyoutFrame( ( Control ) layouts.Content!, "workspace-layouts" );
            layouts.Hide();
            OpenGallery( StudioRibbonTab.Styles, UiText.RibbonStyleGallery, FormattingText.RibbonMoreStyles, "styles-expanded" );
            OpenGallery( StudioRibbonTab.Design, UiText.RibbonBookThemeGallery, FormattingText.RibbonMoreThemes, "design-expanded" );
            OpenGallery( StudioRibbonTab.Design, FormattingText.RibbonColors, FormattingText.RibbonColors, "book-colors" );
            OpenGallery( StudioRibbonTab.View, ShellText.Appearance, UiText.ApplicationTheme, "appearance" );
            DialogFrame( new DialogViewWindow( new StyleEditorDialog( BookStyles.Defaults[ 0 ] ) ), "style-editor" );
            DialogFrame( new DialogViewWindow( new DesignDefinitionDialog( BookThemes.Presets[ 0 ], false ) ), "design-editor" );
            var reading = Track( new DialogViewWindow( new ReadingSettingsDialog( new() ) ) );
            reading.Show( studio );
            var choices = reading.GetVisualDescendants().OfType<ComboBox>().Single( box => AutomationProperties.GetName( box ) == DocumentSurfacesText.RibbonReadingStyle );
            choices.SelectedItem = choices.Items.OfType<ViewChoice<ReadingScheme>>().Single( choice => choice.Value == ReadingScheme.Sepia );
            Frame( reading, "reading-settings" );
            var sample = reading.GetVisualDescendants().OfType<Border>().Single( border => border.Classes.Contains( "studio-design-paper" ) );
            Check( Equals( sample.Background, reading.FindResource( "Studio.Document.SepiaPaper" ) ) );
            reading.Close();
            SelectRibbonPage( studio, StudioRibbonTab.Proofing );
            Frame( studio, "review" );
            Execute( studio, "two-way" );
            SelectRibbonPage( studio, StudioRibbonTab.Compare );
            Frame( studio, "compare-two-way" );
            Execute( studio, "three-way" );
            // #239 and #647. The capture from 4bbc4b5e must show the position for this layout.
            // A dispatcher pass alone can still show the previous two-way status while the map loads.
            Settle( studio );
            var pdf = UiText.Format( NavigationText.PhysicalPdfIndex, studio.Session.Project.PdfPage, studio.PdfPages.Scan.PageCount );
            Check( studio.PositionStatus.Text?.Contains( pdf, StringComparison.Ordinal ) == true );
            Frame( studio, "compare-three-way" );
            Check( Preserved( studio.Session.Project.After!, initial ) );
            return;

            void Frame( TopLevel surface, string name )
            {
                Dispatcher.UIThread.RunJobs();
                surface.UpdateLayout();
                if ( output is null )
                    return;
                if ( _captureReport is not null )
                {
                    _captureReport.Add( surface, name, surface is StudioWindow ? "workspace" : "popup-or-dialog", StudioAppearance.Current.ToString().ToLowerInvariant() );
                    return;
                }
                using var bitmap = surface.CaptureRenderedFrame() ?? throw new InvalidOperationException( "No rendered frame for " + name );
                bitmap.Save( Path.Combine( output, name + ".png" ), PngBitmapEncoderOptions.Default );
            }

            void FlyoutFrame( Control content, string name )
            {
                var top = TopLevel.GetTopLevel( content ) ?? throw new InvalidOperationException( "Detached popup " + name );
                Frame( studio, name );
                if ( top != studio )
                {
                    Frame( top, name + "-popup" );
                }
            }

            void OpenGallery( StudioRibbonTab tab, string groupName, string title, string name )
            {
                var group = OpenRibbonGroup( SelectRibbonPage( studio, tab ), groupName );
                var trigger = group.GetVisualDescendants().OfType<Button>()
                    .First( button => AutomationProperties.GetName( button ) == title && ( button.Flyout ?? button.Tag ) is Flyout );
                // A card gallery opens over its strip from its own button; the other galleries are button flyouts.
                var menu = ( Flyout ) ( trigger.Flyout ?? trigger.Tag )!;
                if ( trigger.Flyout is null )
                {
                    trigger.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
                }
                else
                {
                    menu.ShowAt( trigger );
                }
                Dispatcher.UIThread.RunJobs();
                FlyoutFrame( ( Control ) menu.Content!, name );
                menu.Hide();
            }

            void DialogFrame( Window dialog, string name )
            {
                Track( dialog ).Show( studio );
                Frame( dialog, name );
                dialog.Close();
            }
        } );
    }
}
