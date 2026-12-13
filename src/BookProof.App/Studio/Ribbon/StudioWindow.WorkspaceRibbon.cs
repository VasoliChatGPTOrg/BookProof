using System.Globalization;
using Avalonia.Automation;
using Avalonia.VisualTree;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private TabItem EpubRibbonTab() => RibbonTab( StudioRibbonTab.Epub,
        UiText.EPUB,
        Group( UiText.Source,
            1,
            RibbonLarge( "view-code", UiText.RibbonEditHtml, "code" ),
            Column( RibbonSmall( "stylesheet", UiText.RibbonEditCss, "stylesheet" ), RibbonSmall( "format-source", UiText.FormatSource, "align-left" ) ),
            Column( RibbonSmall( "clean-html", UiText.CleanHTML, "sparkle" ),
                RibbonMenu( UiText.RibbonSourceScope, "document", ( UiText.OptimizationCurrentHtml, CurrentSourceScope ),
                    ( UiText.RibbonWholeBook, WholeBookSourceScope ), ( UiText.OptimizationSelection, SelectionSourceScope ) ) ),
            LanguageMenu() ),
        Group( UiText.RibbonDrafts,
            0,
            RibbonSplit( "apply-drafts", UiText.ApplyDrafts, "accept", ( UiText.RibbonApplySelected, "apply-selected-drafts" ), ( UiText.RibbonApplyAll, "apply-drafts" ) ),
            Column( IconCommand( "drafts", UiText.RibbonDrafts, "draft" ), IconCommand( "discard-draft", UiText.DiscardDraft, "undo" ) ) ),
        Group( UiText.Structure,
            1,
            Column( Row( IconCommand( "toc", UiText.RibbonEditToc, "outline" ),
                RibbonIconMenu( UiText.RibbonSpineOrder, "layers", ( UiText.MoveTheSelectedDocumentEarlier, "file-move-up" ), ( UiText.MoveTheSelectedDocumentLater, "file-move-down" ) ) ),
                Row( IconCommand( "generate-toc", UiText.RibbonGenerateToc, "refresh" ), IconCommand( "page-list", UiText.RibbonPageList, "bookmark" ) ) ) ),
        Group( UiText.RibbonPackage,
            1,
            Column( Row( IconCommand( "metadata", UiText.AllowedMetadata, "info" ), IconCommand( "book-cover", UiText.RibbonCover, "image" ), IconCommand( "edit-manifest", UiText.RibbonManifest, "list" ) ),
                Row( IconCommand( "metadata", UiText.RibbonBookLanguage, "globe" ), IconCommand( "focus-book", UiText.RibbonResources, "folder" ), IconCommand( "metadata", UiText.RibbonIdentifiers, "document" ) ) ) ),
        Group( UiText.Validation,
            0,
            RibbonLarge( "validation", UiText.ValidateCommittedRevision, "validation" ),
            ValidationProfileAndReport(),
            // Cancel is the Validation ribbon's own command, placed again beside the run it stops.
            Column( Row( IconCommand( "accessibility-audit", UiText.RibbonAccessibilityAudit, "eye" ), IconCommand( CancelValidationCommand, UiText.CancelRunningValidation, "close" ) ),
                Row( IconCommand( "problem-previous", UiText.RibbonPreviousProblem, "previous" ), IconCommand( "problem-next", UiText.RibbonNextProblem, "next" ) ) ) ) );

    private TabItem ProofingRibbonTab() => RibbonTab( StudioRibbonTab.Proofing,
        UiText.Review,
        Group( UiText.Proofing,
            0,
            RibbonLarge( "proof-check", UiText.RibbonCheck, "spelling" ),
            Column( RibbonMenu( UiText.RibbonCheckScope, "book", ( UiText.RibbonEntireBook, "proof-scope-book" ), ( UiText.RibbonCurrentSection, "proof-scope-section" ), ( UiText.OptimizationSelection, "proof-scope-selection" ) ),
                RibbonCheck( "proof-live", UiText.RibbonLiveCheck ) ) ),
        Group( UiText.RibbonChecks,
            1,
            Column( RibbonSmall( "proof-spelling", UiText.RibbonSpelling, "spelling" ), RibbonSmall( "proof-grammar", UiText.RibbonGrammar, "grammar" ) ),
            Column( RibbonSmall( "proof-typography", UiText.TypographyGroup, "change-case" ), RibbonSmall( "proof-ocr", UiText.RibbonOcrErrors, "eye" ) ),
            Column( IconCommand( "proof-options", UiText.RibbonProofingOptions, "settings" ), IconCommand( "proof-rules", UiText.RibbonProofingRules, "list" ) ) ),
        Group( UiText.Language,
            1,
            Column( RibbonMenu( UiText.RibbonSelectionLanguage, "languages", ( UiText.SetSelectedXHTMLElementLanguage, "element-language" ), ( UiText.SetCurrentHTMLDocumentLanguage, "document-language" ), ( UiText.RibbonExcludeSelectionFromProofing, "proof-no-language" ) ),
                RibbonSmall( "detect-language", UiText.RibbonDetectLanguage, "globe" ) ),
            Column( RibbonSmall( "book-languages", UiText.RibbonBookLanguages, "languages" ), RibbonSmall( "manage-languages", UiText.RibbonManageLanguages, "settings" ) ) ),
        Group( UiText.RibbonDictionaries,
            0,
            Column( Row( RibbonIconMenu( UiText.RibbonAddWord, "plus", ( UiText.RibbonProjectDictionary, "add-project-word" ), ( UiText.RibbonPersonalDictionary, "add-personal-word" ) ),
                RibbonIconMenu( UiText.RibbonIgnore, "skip", ( UiText.RibbonIgnoreOnce, "ignore-once" ), ( UiText.RibbonIgnoreAll, "ignore-all" ), ( UiText.RibbonManageIgnoreList, "manage-ignore" ) ) ),
                Row( RibbonIconMenu( UiText.RibbonDictionaries,
                    "dictionary",
                    [ .. StudioCommandCatalog.On( StudioCommandSurface.ProofingDictionaries ).Select( command => ( command.Title, command.Id ) ),
                        ( UiText.RibbonManageDictionaries, "manage-dictionaries" ),
                        ( UiText.RibbonImport, "import-dictionary" ),
                        ( UiText.RibbonExport, "export-dictionary" ) ] ),
                    RibbonIconMenu( UiText.RibbonAutocorrect, "refresh", ( UiText.RibbonReplacementLists, "autocorrect-list" ), ( UiText.RibbonAutocorrectOptions, "autocorrect-options" ) ) ) ) ),
        Group( UiText.RibbonTextCleanup,
            2,
            Column( Row( IconCommand( "typography", UiText.RibbonFixOcrErrors, "spelling" ),
                IconCommand( "typography", UiText.RibbonNormalizeTypography, "quote" ),
                RibbonIconMenu( UiText.RibbonTransliterate, "replace", ( UiText.RibbonLatinCyrillic, "transliterate-to-cyrillic" ), ( UiText.RibbonCyrillicLatin, "transliterate-to-latin" ), ( UiText.RibbonOptions, "transliterate" ) ) ),
                Row( IconCommand( "dehyphenate", UiText.RibbonDehyphenate, "hyphen" ),
                    RibbonIconMenu( UiText.RibbonCleanup,
                        "sparkle",
                        ( UiText.RibbonUnicodeNormalization, "cleanup-unicode" ),
                        ( UiText.RibbonWhitespaceCleanup, "cleanup-whitespace" ),
                        ( UiText.RibbonLigatures, "cleanup-ligatures" ),
                        ( UiText.RibbonMixedAlphabets, "cleanup-mixed" ),
                        ( UiText.RibbonRepeatedText, "cleanup-repeated" ),
                        ( UiText.RibbonConfusableCharacters, "cleanup-confusables" ) ) ) ) ),
        Group( UiText.RibbonIssues,
            0,
            Column( Row( IconCommand( "proof-issue-previous", UiText.RibbonPreviousIssue, "previous" ), IconCommand( "proof-issue-next", UiText.RibbonNextIssue, "next" ), _proofingCounter ),
                RibbonMenu( UiText.RibbonIssueFilter,
                    "filter",
                    ( UiText.RibbonAllIssues, "proof-filter-all" ),
                    ( UiText.RibbonSpelling, "proof-filter-spelling" ),
                    ( UiText.RibbonGrammar, "proof-filter-grammar" ),
                    ( UiText.RibbonOcr, "proof-filter-ocr" ),
                    ( UiText.TypographyGroup, "proof-filter-typography" ),
                    ( UiText.RibbonUnresolved, "proof-filter-unresolved" ) ) ),
            RibbonSmall( "issue-navigation", UiText.RibbonNavigateProofingIssues, "list" ),
            RibbonMenu( UiText.Correction, "edit", ( UiText.RibbonReplaceProofingSuggestion, "replace-proof-issue" ), ( UiText.RibbonReplaceAllMatchingFindings, "replace-all-proof" ),
                ( UiText.RibbonAcceptListedSuggestions, "replace-listed-proof" ) ) ) );

    private TabItem CompareRibbonTab() => RibbonTab( StudioRibbonTab.Compare,
        UiText.Compare,
        Group( UiText.Sources,
            0,
            Column( RibbonMenu( UiText.RibbonOriginalOcr, "chevron-down", ( UiText.RibbonChooseFile, "open-original" ), ( UiText.RibbonSourceProperties, "project-properties" ), ( UiText.RibbonRemoveSource, "remove-original-source" ) ),
                RibbonMenu( UiText.RibbonCurrentEpub, "chevron-down", ( UiText.RibbonChooseFile, "open-revision" ), ( UiText.RibbonSourceProperties, "project-properties" ), ( UiText.RibbonRemoveSource, "remove-revision-source" ) ) ),
            Column( RibbonMenu( UiText.RibbonScannedPdf, "chevron-down", ( UiText.RibbonChooseFile, "open-pdf" ), ( UiText.RibbonSourceProperties, "project-properties" ), ( UiText.RibbonRemoveSource, "remove-pdf-source" ) ),
                Row( IconCommand( "project-properties", UiText.RibbonSourceProperties, "info" ),
                    Named( "StudioReferenceSources", RibbonIconMenu( UiText.VisibleReferenceSources, "layers", ( UiText.RibbonOriginalOcr, OriginalReferenceCommand ), ( UiText.RibbonScannedPdf, PdfReferenceCommand ) ) ) ) ) ),
        Group( UiText.Comparison,
            0,
            Column( Row( RibbonSmall( "two-way", UiText.Label2Way, "compare" ), RibbonSmall( "three-way", UiText.Label3Way, "three-way" ), IconCommand( "swap-text-panes", UiText.SwapTextPanes, "sync", checkable: true ) ),
                RibbonMenu( UiText.RibbonDiffOptions, "settings", ( UiText.RibbonTextGranularity, "diff-granularity" ), ( UiText.IgnoreWhitespace, "ignore-whitespace" ), ( UiText.RibbonStyleComparison, "change-types" ), ( UiText.RibbonHtmlStructure, "source-diff" ) ) ),
            CompareOptionsMenu() ),
        Group( UiText.UniformTypographyGroup,
            1,
            Column( RibbonSmall( UniformTypographyCommand, UiText.UniformTypography, "compare", checkable: true ),
                RibbonSmall( UniformTypographySettingsCommand, UiText.UniformTypographySettings, "settings" ) ) ),
        Group( UiText.Changes,
            0,
            Column( Row( IconCommand( "first-change", UiText.RibbonFirstChange, "first" ),
                IconCommand( "previous", UiText.PreviousChange, "previous" ),
                IconCommand( "next", UiText.NextChange, "next" ),
                IconCommand( "last-change", UiText.RibbonLastChange, "last" ),
                _changePosition ),
                Row( RibbonMenu( UiText.RibbonChangeStatus,
                    "filter",
                    ( UiText.RibbonAllChanges, "review-filter-all" ),
                    ( UiText.RibbonUnresolved, "review-filter-pending" ),
                    ( UiText.RibbonConfirmed, "review-filter-reviewed" ),
                    ( UiText.RibbonRestored, "review-filter-restored" ),
                    ( UiText.RibbonSkipped, "review-filter-skipped" ) ),
                    RibbonMenu( UiText.RibbonTypes,
                        "filter",
                        ( UiText.ChangeAspectText, "change-types" ),
                        ( UiText.RibbonFormatting, "change-types" ),
                        ( UiText.RibbonHtmlStructure, "change-types" ),
                        ( UiText.Whitespace, "change-types" ),
                        ( UiText.RibbonPageMarkers, "change-types" ) ) ) ) ),
        Group( UiText.Review,
            0,
            RibbonLarge( "accept", UiText.RibbonConfirmChange, "accept" ),
            Column( RibbonSmall( "restore", UiText.RestoreOriginal, "undo" ), RibbonSmall( "focus-correction", UiText.RibbonEditManually, "edit" ) ),
            Column( RibbonSmall( "skip-change", UiText.RibbonSkipChange, "skip" ), RibbonSmall( "mark-unresolved", UiText.RibbonMarkUnresolved, "restore" ) ) ),
        Group( UiText.RibbonBatch,
            3,
            Column( RibbonMenu( UiText.BatchReview, "layers", ( UiText.RibbonSelectedChanges, "batch-selected" ), ( UiText.RibbonVisibleChanges, "accept-visible" ), ( UiText.RibbonCurrentSection, "accept-file" ), ( UiText.RibbonEntireBook, "batch-whole-book" ) ),
                RibbonSmall( "review-report", UiText.RibbonReviewReport, "export-epub" ) ),
            RibbonSmall( "mode-edit", UiText.ReturnToEditor, "edit" ) ) );

    private TabItem ViewRibbonTab() => RibbonTab( StudioRibbonTab.View,
        UiText.View,
        Group( UiText.Document,
            0,
            // The second row shows the active pane's view and page presentation as icons; each pane header has its own modes.
            Column( Row( RibbonSmall( "focus-find", UiText.FindInEPUB, "search" ), RibbonSmall( "mode-compare", UiText.RibbonStartComparison, "compare" ) ),
                Row( IconCommand( "view-design", UiText.RibbonReading, "book" ),
                    IconCommand( "view-split", UiText.Split, "split" ),
                    IconCommand( "view-code", UiText.Html, "code" ),
                    IconCommand( "reading-fit-width", UiText.FitWidth, "fit-width" ),
                    PresentationOptionsMenu() ) ) ),
        Group( UiText.Appearance, 1,
            Column( AppearanceGallery(), ReadingGallery() ) ),
        Group( UiText.RibbonDisplay,
            1,
            Column( RibbonCheck( "toggle-page-markers", UiText.RibbonPageMarkers ), RibbonCheck( "show-blocks", UiText.RibbonBlockBoundaries ) ),
            Column( RibbonCheck( "formatting-marks", UiText.FormattingMarks ), RibbonCheck( "whitespace", UiText.Whitespace ) ),
            Column( RibbonCheck( "show-formatting", UiText.RibbonDirectFormatting ), RibbonCheck( "show-ocr-diffs", UiText.RibbonOcrDifferences ) ),
            Column( Row( IconCommand( "source-page-previous", UiText.PreviousSourcePage, "previous" ), IconCommand( "source-page-next", UiText.NextSourcePage, "next" ) ),
                RibbonSmall( "source-page-go", UiText.GoToSourcePage, "page-anchor" ) ) ),
        Group( UiText.Panels,
            0,
            Column( Row( IconCommand( "toggle-panel:book", UiText.Contents, "tree" ),
                IconCommand( "toggle-panel:styles", UiText.Styles, "layers" ),
                IconCommand( "toggle-panel:issues", UiText.RibbonIssues, "warning" ),
                IconCommand( "toggle-panel:bookmarks", UiText.RibbonBookmarks, "bookmark" ) ),
                Row( IconCommand( "toggle-panel:find", UiText.RibbonSearchPanel, "search" ),
                    IconCommand( "toggle-panel:source", UiText.RibbonSourceEditor, "code" ),
                    IconCommand( "toggle-panel:dictionaries", UiText.RibbonDictionaries, "dictionary" ),
                    IconCommand( "toggle-panel:history", UiText.History, "history" ) ) ),
            RibbonMenu( UiText.RibbonMorePanels,
                "panels",
                ( UiText.Contents, "toggle-panel:book" ),
                ( UiText.Styles, "toggle-panel:styles" ),
                ( UiText.RibbonIssues, "toggle-panel:issues" ),
                ( UiText.RibbonBookmarks, "toggle-panel:bookmarks" ),
                ( UiText.RibbonSearch, "toggle-panel:find" ),
                ( UiText.Source, "toggle-panel:source" ),
                ( UiText.RibbonDictionaries, "toggle-panel:dictionaries" ),
                ( UiText.History, "toggle-panel:history" ),
                ( UiText.DockFloatPinOrHideWorkspaceTools, "tool-docking" ),
                ( UiText.AutomaticPanelLayout, "auto-panels" ),
                ( UiText.ResizeSourceColumns, "focus-source-divider" ),
                ( UiText.BalanceSourceColumns, "balance-source-columns" ) ),
            PanelToggleControls() ) );

    private readonly TextBlock _layoutName = ChromeText( "" );

    /// <summary>One workspace layout of the picker with the schematic of the panels and editors it shows.</summary>
    private sealed record LayoutChoice( string Id, string Title, bool Navigator, int Editors, bool Inspector, bool Bottom );

    private const string EditingLayout = "layout-edit";

    // The editing workspace has several arrangements, kept with the project; comparisons are identified by their sources.
    private static readonly ( EditingArrangement Arrangement, string Command )[] EditingArrangements =
    [
        ( EditingArrangement.Editing, EditingLayout ), ( EditingArrangement.Reading, "layout-reading" ), ( EditingArrangement.SourceEditing, "layout-source" ),
        ( EditingArrangement.Proofreading, "layout-proofreading" ), ( EditingArrangement.Validation, "layout-validation" )
    ];

    private void RememberEditingArrangement( string command ) =>
        State.EditingArrangement = EditingArrangements.FirstOrDefault( entry => entry.Command == command ).Arrangement;

    private static LayoutChoice[] LayoutChoices() =>
    [
        new( EditingLayout, UiText.RibbonEditing, true, 1, true, false ),
        new( "layout-reading", UiText.RibbonReading, false, 1, false, false ),
        new( "layout-source", UiText.RibbonSourceEditing, true, 2, false, false ),
        new( "layout-proofreading", UiText.RibbonProofreading, false, 1, true, false ),
        new( "layout-compare", UiText.RibbonFullComparison, false, 2, false, true ),
        new( "layout-pdf", UiText.RibbonThreeWayComparison, false, 3, false, true ),
        new( "layout-validation", UiText.Validation, false, 1, false, true )
    ];

    private string ActiveLayout() => WorkspaceLayouts.Current( State ) switch
    {
        WorkspaceLayoutKind.Compare => "layout-compare",
        WorkspaceLayoutKind.PdfCompare => "layout-pdf",
        _ => EditingArrangements.FirstOrDefault( entry => entry.Arrangement == State.EditingArrangement ).Command ?? EditingLayout
    };

    /// <summary>
    /// The header's workspace layout picker: the active layout's name beside its icon. Its panel lists every layout with
    /// a schematic and marks the current one, followed by Save, Manage, Reset and Maximize editor. A narrow header keeps
    /// the icon and the chevron.
    /// </summary>
    private Button WorkspaceLayoutPicker()
    {
        var panel = new Flyout
        {
            Placement = PlacementMode.BottomEdgeAlignedRight,
            FlyoutPresenterClasses = { StudioClasses.GalleryFlyout }
        };
        panel.Opening += ( _, _ ) => panel.Content = LayoutPickerPanel( panel );
        panel.Closed += ( _, _ ) => panel.Content = null;
        var picker = new Button
        {
            Content = Row( Glyph( "layout" ), _layoutName, Glyph( "chevron-down" ) ),
            Flyout = panel,
            Classes = { StudioClasses.Outline, StudioClasses.LayoutPicker }
        };
        Describe( picker, UiText.RibbonLayoutPreset );
        ShowActiveLayoutName();
        return picker;
    }

    private StackPanel LayoutPickerPanel( Flyout flyout )
    {
        var active = ActiveLayout();
        var choices = LayoutChoices();
        var layouts = new StackPanel();
        foreach ( var choice in choices )
        {
            var current = choice.Id == active;
            var row = GalleryListAction( choice.Id,
                choice.Title,
                flyout,
                new Grid
                {
                    ColumnDefinitions = new( "Auto,*,Auto" ),
                    Children =
                    {
                        LayoutSchematic( choice ),
                        At( Text( choice.Title ), 0, 1 ),
                        At( new Border
                    {
                        Child = Glyph( "accept" ),
                        IsVisible = current
                    }, 0, 2 )
                    }
                } );
            row.Classes.Add( StudioClasses.LayoutChoice );
            row.Classes.Set( StudioClasses.Selected, current );
            layouts.Children.Add( row );
        }

        // Layouts the person saved follow the built-in ones; they are told apart by a plain panel glyph instead of a schematic.
        foreach ( var saved in SavedLayouts() )
        {
            var row = GalleryListAction( NamedLayoutPrefix + saved.Name, saved.Name, "panels", flyout );
            row.Classes.AddRange( [ StudioClasses.LayoutChoice, StudioClasses.Markers.SavedLayout ] );
            row.IsEnabled = WorkspaceLayoutUnavailable( LayoutCommand( saved.Kind ) ) is null;
            ToolTip.SetTip( row, UiText.Format( UiText.TwoPartDetail, saved.Name, LayoutTitle( saved.Kind ) ) );
            layouts.Children.Add( row );
        }

        var actions = new StackPanel
        {
            Children =
            {
                GalleryListAction( SaveLayoutAsCommand, UiText.SaveCurrentLayoutCommand, "save", flyout ),
                GalleryListAction( ManageLayoutsCommand, UiText.ManageLayoutsCommand, "settings", flyout ),
                GalleryListAction( "layout-reset", UiText.RibbonResetLayout, "reset-layout", flyout ),
                GalleryListAction( CustomizeWorkspaceCommand, UiText.CustomizeRibbonCommand, "panels", flyout ),
                GalleryListAction( ImportWorkspaceCommand, UiText.ImportWorkspaceCommand, "open", flyout ),
                GalleryListAction( ExportWorkspaceCommand, UiText.ExportWorkspaceCommand, "save", flyout ),
                GalleryListAction( "maximize-editor", UiText.MaximizeEditor, "document", flyout )
            }
        };
        // Reserve the gallery inset inside and outside the flyout on narrow screens.
        var inset = StudioLayout.Metric<Thickness>( "StyleGallery.Expanded.Padding", this );
        return new StackPanel
        {
            MaxWidth = Math.Max( 0, Bounds.Width - 2 * ( inset.Left + inset.Right ) ),
            Classes = { StudioClasses.LayoutPanel },
            Children =
            {
                new StackPanel
                {
                    Classes = { StudioClasses.GalleryHeader },
                    Children =
                    {
                        Text( UiText.Workspaces, StudioClasses.Strong ),
                        Text( UiText.Format( UiText.CurrentWorkspaceFormat, StudioWorkspaces.Title( ActiveWorkspace.Kind ) ), StudioClasses.Muted )
                    }
                },
                WorkspaceChoices( flyout ),
                new StackPanel
                {
                    Classes = { StudioClasses.GalleryHeader },
                    Children =
                    {
                        Text( UiText.WorkspaceLayouts, StudioClasses.Strong ),
                        Text( string.Format( CultureInfo.CurrentCulture, UiText.CurrentLayoutFormat, choices.First( choice => choice.Id == active ).Title ), StudioClasses.Muted )
                    }
                },
                layouts,
                new Border
                {
                    Classes = { StudioClasses.GalleryFooter },
                    Child = actions
                }
            }
        };
    }

    /// <summary>A small drawing of a layout: the header strip, then the navigator, editors and inspector over the tools.</summary>
    private static Border LayoutSchematic( LayoutChoice choice )
    {
        var columns = new List<string>();
        var middle = new Grid();

        if ( choice.Navigator )
        {
            Place( "panel", "Auto" );
        }
        for ( var editor = 0; editor < choice.Editors; editor ++ )
        {
            Place( "editor", "*" );
        }
        if ( choice.Inspector )
        {
            Place( "panel", "Auto" );
        }
        middle.ColumnDefinitions = new( string.Join( ',', columns ) );

        var drawing = new Grid
        {
            RowDefinitions = new( choice.Bottom ? "Auto,*,Auto" : "Auto,*" ),
            Children = { Block( "header" ), At( middle, 1 ) }
        };
        if ( choice.Bottom )
        {
            drawing.Children.Add( At( Block( "tools" ), 2 ) );
        }
        return new Border
        {
            Child = drawing,
            Classes = { StudioClasses.LayoutSchematic }
        };

        static Border Block( string kind ) => new()
        {
            Classes = { StudioClasses.Prefixes.LayoutSchematic + kind }
        };

        void Place( string kind, string width )
        {
            columns.Add( width );
            middle.Children.Add( At( Block( kind ), 0, columns.Count - 1 ) );
        }
    }

    private void ShowActiveLayoutName()
    {
        var active = ActiveLayout();
        var layout = LayoutChoices().First( choice => choice.Id == active ).Title;
        var workspace = ActiveWorkspace.Kind;
        // Edit and Compare are told apart by their layouts; every other workspace is named itself.
        _layoutName.Text = _customWorkspace?.Name ?? ( workspace is WorkspaceKind.Edit or WorkspaceKind.Compare ? layout : StudioWorkspaces.Title( workspace ) );
        if ( _layoutName.GetVisualAncestors().OfType<Button>().FirstOrDefault() is { } picker )
        {
            AutomationProperties.SetHelpText( picker, UiText.Format( UiText.WorkspacePickerHelp, StudioWorkspaces.Title( workspace ), layout ) );
        }
    }
}
