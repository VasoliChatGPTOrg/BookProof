using Vipl.BookProof.EpubNavigation;
using Vipl.BookProof.ReviewEngine;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Shell;

namespace Vipl.BookProof.App.Dialogs;

/// <summary>Shows each editor as a themed dialog owned by the requesting window.</summary>
internal sealed class StudioDialogs( IWorkspaceStorage storage ) : IStudioDialogs
{
    public Task<SourceCleanupPreview?> CleanupAsync( Window owner, string source ) => DialogViewWindow.ShowAsync<SourceCleanupPreview?>( owner, new SourceCleanupDialog( source ) );

    public Task<string?> SourceTagAsync( Window owner, bool wrap ) => DialogViewWindow.ShowAsync<string?>( owner, new SourceTagDialog( wrap ) );

    public Task<LinkEdit?> LinkAsync( Window owner, LinkDialogRequest request ) => DialogViewWindow.ShowAsync<LinkEdit?>( owner, new SourceLinkDialog( request ) );

    public Task<ImageDialogChoice?> ImageAsync( Window owner, ImageDialogRequest request ) =>
        DialogViewWindow.ShowAsync<ImageDialogChoice?>( owner, new SourceImageDialog( ImageFilesOf( storage ), request ) );

    /// <summary>The image dialog's access to files outside the book through <paramref name="storage"/>.</summary>
    internal static ImageFiles ImageFilesOf( IWorkspaceStorage storage ) =>
        new( provider => storage.PickAsync( provider, RichContentText.ImportImageFile, [ .. ImageAsset.FilePatterns ] ), storage.ReadImageAsync );

    public Task<TableEdit?> TableAsync( Window owner, SourceTableTarget target, TableOperation initial ) => DialogViewWindow.ShowAsync<TableEdit?>( owner, new SourceTableDialog( target, initial ) );

    public Task<FootnoteEdit?> FootnoteAsync( Window owner, SourceFootnoteTarget target, bool canSet ) => DialogViewWindow.ShowAsync<FootnoteEdit?>( owner, new FootnoteDialog( target, canSet ) );

    public Task<PageMarkerEdit?> PageMarkerAsync( Window owner, SourcePageMarkerTarget target, bool canSet ) => DialogViewWindow.ShowAsync<PageMarkerEdit?>( owner, new PageMarkerDialog( target, canSet ) );

    public Task<PasteMode?> PasteAsync( Window owner, SanitizedClipboard content ) => DialogViewWindow.ShowAsync<PasteMode?>( owner, new PasteDialog( content ) );

    public Task<TypographyPreview?> TypographyAsync( Window owner, TypographyDialogRequest request ) =>
        DialogViewWindow.ShowAsync<TypographyPreview?>( owner, new TypographyDialog( request ) );

    public Task<TransformRulesChoice?> TransformRulesAsync( Window owner, TransformRulesRequest request ) =>
        DialogViewWindow.ShowAsync<TransformRulesChoice?>( owner, new TransformRulesDialog( request ) );

    public Task<CssRulesChoice?> CssRulesAsync( Window owner, CssRulesRequest request ) =>
        DialogViewWindow.ShowAsync<CssRulesChoice?>( owner, new CssRulesDialog( request ) );

    public Task<HtmlRulesChoice?> HtmlRulesAsync( Window owner, HtmlRulesRequest request ) =>
        DialogViewWindow.ShowAsync<HtmlRulesChoice?>( owner, new HtmlRulesDialog( request ) );

    public Task<HtmlMovePreview?> MoveElementsAsync( Window owner, MoveElementsRequest request ) =>
        DialogViewWindow.ShowAsync<HtmlMovePreview?>( owner, new MoveElementsDialog( request ) );

    public Task<PreparationSelection<TextNormalizationOptions, TextNormalizationFinding>?> TextNormalizationAsync( Window owner, TextNormalizationRequest request ) =>
        DialogViewWindow.ShowAsync<PreparationSelection<TextNormalizationOptions, TextNormalizationFinding>?>( owner, new TextNormalizationDialog( request, PrintSetupText.PrintCommandNormalizeText ) );

    public Task<PreparationSelection<OcrHeuristicOptions, HeuristicProposal>?> OcrHeuristicsAsync( Window owner, OcrHeuristicsRequest request ) =>
        DialogViewWindow.ShowAsync<PreparationSelection<OcrHeuristicOptions, HeuristicProposal>?>( owner, new OcrHeuristicsDialog( request,
            new( PrintSetupText.PrintCommandHeuristics, PrintSetupText.PrintSettingUnwrapFactor, PrintSetupText.PrintSettingSceneReplacement, RuleCaption ) ) );

    private static string RuleCaption( HeuristicRule rule ) => rule switch
    {
        HeuristicRule.Unwrap => PrintSetupText.PrintSettingUnwrap,
        HeuristicRule.Dehyphenate => PrintSetupText.PrintSettingDehyphenate,
        HeuristicRule.BlankParagraphs => PrintSetupText.PrintSettingBlankParas,
        HeuristicRule.SceneBreaks => PrintSetupText.PrintSettingSceneBreaks,
        HeuristicRule.EntityIndent => PrintSetupText.PrintSettingEntityIndent,
        HeuristicRule.RenumberHeadings => PrintSetupText.PrintSettingRenumberHeadings,
        HeuristicRule.Italicize => PrintSetupText.PrintSettingItalicize,
        _ => PrintSetupText.PrintSettingDetectHeadings
    };

    public Task<StructureReviewOptions?> StructureDetectionAsync( Window owner, StructureDetectionRequest request ) =>
        DialogViewWindow.ShowAsync<StructureReviewOptions?>( owner, new StructureDetectionDialog( request,
            new( PrintSetupText.PrintSettingChapterXpath,
                PrintSetupText.PrintSettingChapterMark,
                PrintSetupText.PrintSettingBreakXpath,
                PrintSetupText.PrintSettingStartXpath,
                PrintSetupText.PrintSettingRemoveFirstImage,
                [ PrintSetupText.PrintSettingTocLevel1, PrintSetupText.PrintSettingTocLevel2, PrintSetupText.PrintSettingTocLevel3 ],
                MarkCaption ) ) );

    /// <summary>A chapter separator as the print setting names its choice.</summary>
    private static string MarkCaption( ChapterMark mark ) =>
        PrintSettingText.Choice( PrintSettingRegistry.Find( "chapterMark" )!, StructureReviewOptions.ChapterMarkChoices[ ( int ) mark ] );

    public Task<HistoryDirection?> HistoryAsync( Window owner, HistoryOverview overview ) => DialogViewWindow.ShowAsync<HistoryDirection?>( owner, new HistoryDialog( overview ) );

    public Task<StyleUse?> StyleUsageAsync( Window owner, string title, IReadOnlyList<StyleUsageEntry> usage, string? selectedStyleId )
        => ShowViewAsync<StyleUse?>( owner, new StyleUsageDialog( title, usage, selectedStyleId ) );

    public Task<StyleInventoryChoice?> StyleInventoryAsync( Window owner, StyleInventoryRequest request ) => ShowViewAsync<StyleInventoryChoice?>( owner, new StyleInventoryDialog( request ) );

    public Task<UnusedStyleRemoval?> UnusedStylesAsync( Window owner, UnusedStyles unused ) => ShowViewAsync<UnusedStyleRemoval?>( owner, new UnusedStylesDialog( unused ) );

    public Task<ImmutableArray<ManifestItem>?> ManifestAsync( Window owner, ManifestForm form ) => DialogViewWindow.ShowAsync<ImmutableArray<ManifestItem>?>( owner, new ManifestDialog( form ) );

    public Task<BookCoverChoice?> BookCoverAsync( Window owner, BookCoverState state ) => DialogViewWindow.ShowAsync<BookCoverChoice?>( owner, new BookCoverDialog( state ) );

    public Task<ImmutableArray<PageListEntry>?> PageListAsync( Window owner, PageListDialogRequest request ) => DialogViewWindow.ShowAsync<ImmutableArray<PageListEntry>?>( owner, new PageListDialog( request ) );

    public Task<ImmutableHashSet<string>?> FootnoteNumberingAsync( Window owner, Func<IReadOnlySet<string>, FootnoteNumberingPreview> preview )
        => DialogViewWindow.ShowAsync<ImmutableHashSet<string>?>( owner, new FootnoteNumberingDialog( preview ) );

    public Task<string?> RenameStyleAsync( Window owner, NamedStyle style ) => ShowViewAsync<string?>( owner, new RenameStyleDialog( style ) );

    public Task<BookDesignPalette?> CustomBookPaletteAsync( Window owner, IReadOnlyList<string> initial, IReadOnlyCollection<string> takenNames )
        => ShowViewAsync<BookDesignPalette?>( owner, new BookPaletteDialog( initial, takenNames ) );

    public Task<string?> ChooseBookPaletteAsync( Window owner, IReadOnlyList<ViewChoice<string>> palettes )
        => DialogViewWindow.ShowAsync<string?>( owner, new TextChoiceDialog( UiText.RibbonApplyBookColors, palettes, UiText.ApplyBookColors ) );

    public Task<string?> IndexEntryAsync( Window owner, SourceIndexTarget target ) => DialogViewWindow.ShowAsync<string?>( owner, new IndexEntryDialog( target ) );

    public Task<AnnotationNoteChoice?> AnnotationNoteAsync( Window owner, string excerpt, string? note, string color )
        => DialogViewWindow.ShowAsync<AnnotationNoteChoice?>( owner, new AnnotationNoteDialog( excerpt, note, color ) );

    public Task<AccessibilityAuditFinding?> AccessibilityFindingsAsync( Window owner, FindingsSnapshot audit )
        => DialogViewWindow.ShowAsync<AccessibilityAuditFinding?>( owner, new AccessibilityFindingsDialog( audit ) );

    public Task<string?> CrossReferenceAsync( Window owner, IReadOnlyList<CrossReferenceTarget> targets ) => DialogViewWindow.ShowAsync<string?>( owner, new CrossReferenceDialog( targets ) );

    public Task<bool?> ClipboardTableAsync( Window owner, ClipboardTable table ) => DialogViewWindow.ShowAsync<bool?>( owner, new ClipboardTableDialog( table ) );

    public Task<bool> ImportBookDesignAsync( Window owner, BookDesignImport import ) => ShowViewAsync<bool>( owner, new BookDesignImportDialog( import ) );

    public Task<string?> RenameBookDesignAsync( Window owner, BookTheme design ) => ShowViewAsync<string?>( owner, new RenameBookDesignDialog( design ) );

    public Task<string?> LayoutNameAsync( Window owner, LayoutNameRequest request ) => DialogViewWindow.ShowAsync<string?>( owner, new LayoutNameDialog( request ) );

    public Task<CustomWorkspace?> WorkspaceDesignAsync( Window owner, WorkspaceDesignRequest request ) => DialogViewWindow.ShowAsync<CustomWorkspace?>( owner, new WorkspaceDesignerDialog( request ) );

    public Task<string?> BookmarkNameAsync( Window owner, BookBookmark bookmark ) => DialogViewWindow.ShowAsync<string?>( owner, new BookmarkNameDialog( bookmark ) );

    public Task<int?> SourcePageAsync( Window owner, SourcePageRequest request ) => DialogViewWindow.ShowAsync<int?>( owner, new SourcePageDialog( request ) );

    public Task<ImmutableArray<NamedWorkspaceLayout>?> ManageLayoutsAsync( Window owner, LayoutNameRequest request, Func<WorkspaceLayoutKind, string> kindTitle )
        => DialogViewWindow.ShowAsync<ImmutableArray<NamedWorkspaceLayout>?>( owner, new ManageLayoutsDialog( request.Layouts, request.Reserved, kindTitle ) );

    public Task<int?> TocLevelAsync( Window owner ) => DialogViewWindow.ShowAsync<int?>( owner, new TocLevelDialog() );

    public Task<string?> AnchorAsync( Window owner, string path, ImmutableHashSet<string> usedIds, string suggested )
        => DialogViewWindow.ShowAsync<string?>( owner, new AnchorDialog( path, usedIds, suggested ) );

    public Task<ImmutableArray<string>?> StyleExportAsync( Window owner, IReadOnlyList<NamedStyle> styles ) => ShowViewAsync<ImmutableArray<string>?>( owner, new StyleExportDialog( styles ) );

    public Task<ImmutableArray<StyleImportAction>?> StyleImportAsync( Window owner, ImmutableArray<StyleImportEntry> entries )
        => ShowViewAsync<ImmutableArray<StyleImportAction>?>( owner, new StyleImportDialog( entries ) );

    public Task<StyleMergeChoice?> StyleMergeAsync( Window owner, StyleCatalogRequest catalog, ImmutableArray<ImmutableArray<NamedStyle>> candidates, Func<string, IReadOnlyCollection<string>, StyleMergePreview> preview )
        => ShowViewAsync<StyleMergeChoice?>( owner, new StyleMergeDialog( catalog, candidates, preview ) );

    public Task<StyleReplacementChoice?> StyleReplacementAsync( Window owner, StyleCatalogRequest catalog, string? activePath, Func<string, string, string?, StyleReplacementPreview> preview )
        => ShowViewAsync<StyleReplacementChoice?>( owner, new StyleReplacementDialog( catalog, activePath, preview ) );

    public Task<StyleFromSelectionChoice?> StyleFromSelectionAsync( Window owner, StyleSeed seed, string suggestedName )
        => ShowViewAsync<StyleFromSelectionChoice?>( owner, new StyleFromSelectionDialog( seed, suggestedName ) );

    public Task<PendingDraftChoice?> PendingDraftsAsync( Window owner, PendingChanges changes, string? activePath ) => DialogViewWindow.ShowAsync<PendingDraftChoice?>( owner, new PendingDraftsDialog( changes, activePath ) );

    public Task<LanguageSetting?> LanguageAsync( Window owner, string path, SourceLanguageTarget target, bool canSet )
        => DialogViewWindow.ShowAsync<LanguageSetting?>( owner, new LanguageDialog( path, target, canSet ) );

    public Task<SourceLineChoice?> SourceLineAsync( Window owner, string path, int[] lengths, SourceLineChoice current )
        => DialogViewWindow.ShowAsync<SourceLineChoice?>( owner, new SourceLineDialog( path, lengths, current ) );

    public Task<SourceViewChoice?> SourceViewAsync( Window owner, SourceViewChoice current ) => DialogViewWindow.ShowAsync<SourceViewChoice?>( owner, new SourceViewDialog( current ) );

    public Task<PresentationChoice?> PresentationAsync( Window owner, DocumentPresentation paper, double zoom )
        => DialogViewWindow.ShowAsync<PresentationChoice?>( owner, new PresentationDialog( paper, zoom ) );

    public Task<NamedStyle?> StyleAsync( Window owner, NamedStyle style, bool create, StyleEditorContext? context = null ) =>
        ShowViewAsync<NamedStyle?>( owner, new StyleEditorDialog( style, create, context ) );

    public Task<ReadingPreferences?> ReadingAsync( Window owner, ReadingPreferences current, DocumentPresentation book ) =>
        DialogViewWindow.ShowAsync<ReadingPreferences?>( owner, new ReadingSettingsDialog( current, book ) );

    public Task<string?> ColorAsync( Window owner ) => DialogViewWindow.ShowAsync<string?>( owner, new RibbonColorDialog() );

    public Task<BookTheme?> DesignDefinitionAsync( Window owner, BookTheme initial, bool create ) =>
        ShowViewAsync<BookTheme?>( owner, new DesignDefinitionDialog( initial, create ) );

    public Task<BookThemeChange?> BookThemesAsync( Window owner, BookThemeRequest request )
        => ShowViewAsync<BookThemeChange?>( owner, new BookThemesDialog( request ) );

    public Task<StyleOptimizationSettings?> StyleOptimizationOptionsAsync( Window owner, bool currentAvailable, bool selectionAvailable )
        => ShowViewAsync<StyleOptimizationSettings?>( owner, new StyleOptimizationOptionsDialog( currentAvailable, selectionAvailable ) );

    public Task<StyleOptimizationChoice?> StyleOptimizationPreviewAsync( Window owner, StyleOptimizationPreview preview )
        => ShowViewAsync<StyleOptimizationChoice?>( owner, new StyleOptimizationPreviewDialog( preview ) );

    public Task<ImmutableDictionary<string, string>?> ParagraphFormattingAsync( Window owner, ParagraphFormatRequest request )
        => ShowViewAsync<ImmutableDictionary<string, string>?>( owner, new ParagraphFormattingDialog( request ) );

    public Task<ImmutableDictionary<string, string>?> StyleUpdateAsync( Window owner, StyleUpdatePreview preview )
        => ShowViewAsync<ImmutableDictionary<string, string>?>( owner, new StyleUpdateDialog( preview ) );

    public Task<PdfReferenceRegion?> PdfRegionAsync( Window owner, PdfReferenceRegion current, int pages )
        => DialogViewWindow.ShowAsync<PdfReferenceRegion?>( owner, new PdfRegionDialog( current, pages ) );

    public Task<ValidationProfile?> ValidationProfileAsync( Window owner, ValidationProfile current )
        => DialogViewWindow.ShowAsync<ValidationProfile?>( owner, new ValidationProfileDialog( current ) );

    public Task<MetadataForm?> MetadataAsync( Window owner, MetadataForm current )
        => DialogViewWindow.ShowAsync<MetadataForm?>( owner, new MetadataDialog( current ) );

    public Task<TocForm?> TableOfContentsAsync( Window owner, TocDialogRequest request )
        => DialogViewWindow.ShowAsync<TocForm?>( owner, new TableOfContentsDialog( request ) );

    public Task<ImmutableArray<ElementAttribute>?> AttributesAsync( Window owner, AttributeDialogRequest request )
        => DialogViewWindow.ShowAsync<ImmutableArray<ElementAttribute>?>( owner, new AttributesDialog( request ) );

    public Task<FileNameChoice?> FileNameAsync( Window owner, FileNameRequest request )
        => DialogViewWindow.ShowAsync<FileNameChoice?>( owner, new FileNameDialog( request ) );

    public Task SourceComparisonAsync( Window owner, ImmutableArray<SourceFileComparison> files ) => DialogViewWindow.ShowAsync<object?>( owner, new SourceComparisonDialog( files ) );

    public Task<InspectionSource?> ComparisonDetailsAsync( Window owner, ComparisonDetails report ) => DialogViewWindow.ShowAsync<InspectionSource?>( owner, new ComparisonDetailsDialog( report ) );

    public Task<StructureOverviewChoice?> StructureOverviewAsync( Window owner, StructureOverviewRequest request ) => DialogViewWindow.ShowAsync<StructureOverviewChoice?>( owner, new StructureOverviewDialog( request ) );

#if BOOKPROOF_PUBLISHING
    public Task<string?> PublicationReadinessAsync( Window owner, PublicationReadiness readiness )
    {
        var targets = owner is StudioWindow studio ? studio.OutputTargets : new PublicationTargets( _ => false );
        return DialogViewWindow.ShowAsync<string?>( owner, new PublicationReadinessDialog( readiness, targets.Settle, targets.Epub ) );
    }
#endif

    public async Task<PrintPreflightChoice> PrintPreflightAsync( Window owner, PrintPreflightReport report ) =>
        await DialogViewWindow.ShowAsync<PrintPreflightChoice?>( owner, new PrintPreflightDialog( report ) ) ?? new( PrintPreflightAction.Close );

    public async Task<bool> ReviewBatchAsync( Window owner, ReviewBatchRequest request ) => await DialogViewWindow.ShowAsync<bool?>( owner, new ReviewBatchDialog( request ) ) == true;

    public async Task<RecoveryDecision> RecoveryAsync( Window owner, IReadOnlyList<RecoveryVersion> versions )
        => await DialogViewWindow.ShowAsync<RecoveryDecision?>( owner, new RecoveryDialog( versions ) ) ?? new( RecoveryAction.Later );

    /// <summary>Shows a dialog whose content a module owns in the application's dialog window.</summary>
    private static Task<T> ShowViewAsync<T>( Window owner, DialogView view ) => DialogViewWindow.ShowAsync<T>( owner, view );
}
