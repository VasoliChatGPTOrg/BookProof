using Vipl.BookProof.App.Dialogs.Source;

namespace Vipl.BookProof.App.Dialogs;

/// <summary>Shows each editor as a themed dialog owned by the requesting window.</summary>
internal sealed class StudioDialogs( IWorkspaceStorage storage ) : IStudioDialogs
{
    public Task<SourceCleanupPreview?> CleanupAsync( Window owner, string source ) => new SourceCleanupDialog( source ).ShowDialog<SourceCleanupPreview?>( owner );

    public Task<string?> SourceTagAsync( Window owner, bool wrap ) => new SourceTagDialog( wrap ).ShowDialog<string?>( owner );

    public Task<LinkEdit?> LinkAsync( Window owner, LinkDialogRequest request ) => new SourceLinkDialog( request ).ShowDialog<LinkEdit?>( owner );

    public async Task<ImageDialogChoice?> ImageAsync( Window owner, ImageDialogRequest request )
    {
        using var dialog = new SourceImageDialog( storage, request );
        return await dialog.ShowDialog<ImageDialogChoice?>( owner );
    }

    public Task<TableEdit?> TableAsync( Window owner, SourceTableTarget target, TableOperation initial ) => new SourceTableDialog( target, initial ).ShowDialog<TableEdit?>( owner );

    public Task<FootnoteEdit?> FootnoteAsync( Window owner, SourceFootnoteTarget target, bool canSet ) => new FootnoteDialog( target, canSet ).ShowDialog<FootnoteEdit?>( owner );

    public Task<PageMarkerEdit?> PageMarkerAsync( Window owner, SourcePageMarkerTarget target, bool canSet ) => new PageMarkerDialog( target, canSet ).ShowDialog<PageMarkerEdit?>( owner );

    public Task<PasteMode?> PasteAsync( Window owner, SanitizedClipboard content ) => new PasteDialog( content ).ShowDialog<PasteMode?>( owner );

    public async Task<TypographyPreview?> TypographyAsync( Window owner, TypographyDialogRequest request )
    {
        using var dialog = new TypographyDialog( request );
        return await dialog.ShowDialog<TypographyPreview?>( owner );
    }

    public async Task<TransformRulesChoice?> TransformRulesAsync( Window owner, TransformRulesRequest request )
    {
        using var dialog = new TransformRulesDialog( request );
        return await dialog.ShowDialog<TransformRulesChoice?>( owner );
    }

    public async Task<CssRulesChoice?> CssRulesAsync( Window owner, CssRulesRequest request )
    {
        using var dialog = new CssRulesDialog( request );
        return await dialog.ShowDialog<CssRulesChoice?>( owner );
    }

    public async Task<HtmlRulesChoice?> HtmlRulesAsync( Window owner, HtmlRulesRequest request )
    {
        using var dialog = new HtmlRulesDialog( request );
        return await dialog.ShowDialog<HtmlRulesChoice?>( owner );
    }

    public async Task<HtmlMovePreview?> MoveElementsAsync( Window owner, MoveElementsRequest request )
    {
        var dialog = new MoveElementsDialog( request );
        return await dialog.ShowDialog<HtmlMovePreview?>( owner );
    }

    public async Task<PreparationSelection<TextNormalizationOptions, TextNormalizationFinding>?> TextNormalizationAsync( Window owner, TextNormalizationRequest request )
    {
        using var dialog = new TextNormalizationDialog( request );
        return await dialog.ShowDialog<PreparationSelection<TextNormalizationOptions, TextNormalizationFinding>?>( owner );
    }

    public async Task<PreparationSelection<OcrHeuristicOptions, HeuristicProposal>?> OcrHeuristicsAsync( Window owner, OcrHeuristicsRequest request )
    {
        using var dialog = new OcrHeuristicsDialog( request );
        return await dialog.ShowDialog<PreparationSelection<OcrHeuristicOptions, HeuristicProposal>?>( owner );
    }

    public async Task<StructureReviewOptions?> StructureDetectionAsync( Window owner, StructureDetectionRequest request )
    {
        using var dialog = new StructureDetectionDialog( request );
        return await dialog.ShowDialog<StructureReviewOptions?>( owner );
    }

    public Task<HistoryDirection?> HistoryAsync( Window owner, HistoryOverview overview ) => new HistoryDialog( overview ).ShowDialog<HistoryDirection?>( owner );

    public Task<StyleUse?> StyleUsageAsync( Window owner, string title, IReadOnlyList<StyleUsageEntry> usage, string? selectedStyleId )
        => new StyleUsageDialog( title, usage, selectedStyleId ).ShowDialog<StyleUse?>( owner );

    public Task<StyleInventoryChoice?> StyleInventoryAsync( Window owner, StyleInventoryRequest request ) => new StyleInventoryDialog( request ).ShowDialog<StyleInventoryChoice?>( owner );

    public Task<UnusedStyleRemoval?> UnusedStylesAsync( Window owner, UnusedStyles unused ) => new UnusedStylesDialog( unused ).ShowDialog<UnusedStyleRemoval?>( owner );

    public Task<ImmutableArray<ManifestItem>?> ManifestAsync( Window owner, ManifestForm form ) => new ManifestDialog( form ).ShowDialog<ImmutableArray<ManifestItem>?>( owner );

    public Task<BookCoverChoice?> BookCoverAsync( Window owner, BookCoverState state ) => new BookCoverDialog( state ).ShowDialog<BookCoverChoice?>( owner );

    public Task<ImmutableArray<PageListEntry>?> PageListAsync( Window owner, PageListDialogRequest request ) => new PageListDialog( request ).ShowDialog<ImmutableArray<PageListEntry>?>( owner );

    public Task<ImmutableHashSet<string>?> FootnoteNumberingAsync( Window owner, Func<IReadOnlySet<string>, FootnoteNumberingPreview> preview )
        => new FootnoteNumberingDialog( preview ).ShowDialog<ImmutableHashSet<string>?>( owner );

    public Task<string?> RenameStyleAsync( Window owner, NamedStyle style ) => new RenameStyleDialog( style ).ShowDialog<string?>( owner );

    public Task<BookDesignPalette?> CustomBookPaletteAsync( Window owner, IReadOnlyList<string> initial, IReadOnlyCollection<string> takenNames )
        => new BookPaletteDialog( initial, takenNames ).ShowDialog<BookDesignPalette?>( owner );

    public Task<string?> ChooseBookPaletteAsync( Window owner, IReadOnlyList<ViewChoice<string>> palettes )
        => new TextChoiceDialog( UiText.RibbonApplyBookColors, palettes, UiText.ApplyBookColors ).ShowDialog<string?>( owner );

    public Task<string?> IndexEntryAsync( Window owner, SourceIndexTarget target ) => new IndexEntryDialog( target ).ShowDialog<string?>( owner );

    public Task<AnnotationNoteChoice?> AnnotationNoteAsync( Window owner, string excerpt, string? note, string color )
        => new AnnotationNoteDialog( excerpt, note, color ).ShowDialog<AnnotationNoteChoice?>( owner );

    public Task<AccessibilityFinding?> AccessibilityFindingsAsync( Window owner, IReadOnlyList<AccessibilityFinding> findings )
        => new AccessibilityFindingsDialog( findings ).ShowDialog<AccessibilityFinding?>( owner );

    public Task<References.CitationInsertChoice?> CitationInsertAsync( Window owner, CitationInsertionContext context )
        => new References.CitationInsertDialog( context ).ShowDialog<References.CitationInsertChoice?>( owner );

    public Task<CitationItem[]?> CitationLinkAsync( Window owner, CitationLinkTarget target, IReadOnlyList<BibliographicItem> records )
        => new References.CitationLinkDialog( target, records ).ShowDialog<CitationItem[]?>( owner );

    public Task<CitationItem[]?> CitationEditAsync( Window owner, CitationOccurrence occurrence, IReadOnlyList<BibliographicItem> records )
        => new References.CitationEditDialog( occurrence, records ).ShowDialog<CitationItem[]?>( owner );

    public Task<CitationUnlinkScope?> UnlinkCitationsAsync( Window owner, IReadOnlyDictionary<CitationUnlinkScope, ImmutableArray<CitationOccurrence>> scopes, CitationUnlinkScope initial )
        => new References.UnlinkCitationsDialog( scopes, initial ).ShowDialog<CitationUnlinkScope?>( owner );

    public Task<string?> CrossReferenceAsync( Window owner, IReadOnlyList<CrossReferenceTarget> targets ) => new CrossReferenceDialog( targets ).ShowDialog<string?>( owner );

    public Task<bool?> ClipboardTableAsync( Window owner, ClipboardTable table ) => new ClipboardTableDialog( table ).ShowDialog<bool?>( owner );

    public Task<bool> ImportBookDesignAsync( Window owner, BookDesignImport import ) => new BookDesignImportDialog( import ).ShowDialog<bool>( owner );

    public Task<string?> RenameBookDesignAsync( Window owner, BookTheme design ) => new RenameBookDesignDialog( design ).ShowDialog<string?>( owner );

    public Task<string?> LayoutNameAsync( Window owner, LayoutNameRequest request ) => new LayoutNameDialog( request ).ShowDialog<string?>( owner );

    public Task<CustomWorkspace?> WorkspaceDesignAsync( Window owner, WorkspaceDesignRequest request ) => new WorkspaceDesignerDialog( request ).ShowDialog<CustomWorkspace?>( owner );

    public Task<string?> BookmarkNameAsync( Window owner, BookBookmark bookmark ) => new BookmarkNameDialog( bookmark ).ShowDialog<string?>( owner );

    public Task<int?> SourcePageAsync( Window owner, SourcePageRequest request ) => new SourcePageDialog( request ).ShowDialog<int?>( owner );

    public Task<ImmutableArray<NamedWorkspaceLayout>?> ManageLayoutsAsync( Window owner, LayoutNameRequest request, Func<WorkspaceLayoutKind, string> kindTitle )
        => new ManageLayoutsDialog( request.Layouts, request.Reserved, kindTitle ).ShowDialog<ImmutableArray<NamedWorkspaceLayout>?>( owner );

    public Task<int?> TocLevelAsync( Window owner ) => new TocLevelDialog().ShowDialog<int?>( owner );

    public Task<string?> AnchorAsync( Window owner, string path, ImmutableHashSet<string> usedIds, string suggested )
        => new AnchorDialog( path, usedIds, suggested ).ShowDialog<string?>( owner );

    public Task<ImmutableArray<string>?> StyleExportAsync( Window owner, IReadOnlyList<NamedStyle> styles ) => new StyleExportDialog( styles ).ShowDialog<ImmutableArray<string>?>( owner );

    public Task<ImmutableArray<StyleImportAction>?> StyleImportAsync( Window owner, ImmutableArray<StyleImportEntry> entries )
        => new StyleImportDialog( entries ).ShowDialog<ImmutableArray<StyleImportAction>?>( owner );

    public Task<StyleMergeChoice?> StyleMergeAsync( Window owner, StyleCatalogRequest catalog, ImmutableArray<ImmutableArray<NamedStyle>> candidates, Func<string, IReadOnlyCollection<string>, StyleMergePreview> preview )
        => new StyleMergeDialog( catalog, candidates, preview ).ShowDialog<StyleMergeChoice?>( owner );

    public Task<StyleReplacementChoice?> StyleReplacementAsync( Window owner, StyleCatalogRequest catalog, string? activePath, Func<string, string, string?, StyleReplacementPreview> preview )
        => new StyleReplacementDialog( catalog, activePath, preview ).ShowDialog<StyleReplacementChoice?>( owner );

    public Task<StyleFromSelectionChoice?> StyleFromSelectionAsync( Window owner, StyleSeed seed, string suggestedName )
        => new StyleFromSelectionDialog( seed, suggestedName ).ShowDialog<StyleFromSelectionChoice?>( owner );

    public Task<PendingDraftChoice?> PendingDraftsAsync( Window owner, PendingChanges changes, string? activePath ) => new PendingDraftsDialog( changes, activePath ).ShowDialog<PendingDraftChoice?>( owner );

    public Task<LanguageSetting?> LanguageAsync( Window owner, string path, SourceLanguageTarget target, bool canSet )
        => new LanguageDialog( path, target, canSet ).ShowDialog<LanguageSetting?>( owner );

    public Task<SourceLineChoice?> SourceLineAsync( Window owner, string path, int[] lengths, SourceLineChoice current )
        => new SourceLineDialog( path, lengths, current ).ShowDialog<SourceLineChoice?>( owner );

    public Task<SourceViewChoice?> SourceViewAsync( Window owner, SourceViewChoice current ) => new SourceViewDialog( current ).ShowDialog<SourceViewChoice?>( owner );

    public Task<PresentationChoice?> PresentationAsync( Window owner, DocumentPresentation paper, double zoom )
        => new PresentationDialog( paper, zoom ).ShowDialog<PresentationChoice?>( owner );

    public Task<NamedStyle?> StyleAsync( Window owner, NamedStyle style, bool create, StyleEditorContext? context = null ) =>
        new StyleEditorDialog( style, create, context ).ShowDialog<NamedStyle?>( owner );

    public Task<ReadingPreferences?> ReadingAsync( Window owner, ReadingPreferences current, DocumentPresentation book ) =>
        new ReadingSettingsDialog( current, book ).ShowDialog<ReadingPreferences?>( owner );

    public Task<string?> ColorAsync( Window owner ) => new RibbonColorDialog().ShowDialog<string?>( owner );

    public Task<BookTheme?> DesignDefinitionAsync( Window owner, BookTheme initial, bool create ) =>
        new DesignDefinitionDialog( initial, create ).ShowDialog<BookTheme?>( owner );

    public Task<BookThemeChange?> BookThemesAsync( Window owner, BookThemeRequest request )
        => new BookThemesDialog( request ).ShowDialog<BookThemeChange?>( owner );

    public Task<StyleOptimizationSettings?> StyleOptimizationOptionsAsync( Window owner, bool currentAvailable, bool selectionAvailable )
        => new StyleOptimizationOptionsDialog( currentAvailable, selectionAvailable ).ShowDialog<StyleOptimizationSettings?>( owner );

    public Task<StyleOptimizationChoice?> StyleOptimizationPreviewAsync( Window owner, StyleOptimizationPreview preview )
        => new StyleOptimizationPreviewDialog( preview ).ShowDialog<StyleOptimizationChoice?>( owner );

    public Task<ImmutableDictionary<string, string>?> ParagraphFormattingAsync( Window owner, ParagraphFormatRequest request )
        => new ParagraphFormattingDialog( request ).ShowDialog<ImmutableDictionary<string, string>?>( owner );

    public Task<ImmutableDictionary<string, string>?> StyleUpdateAsync( Window owner, StyleUpdatePreview preview )
        => new StyleUpdateDialog( preview ).ShowDialog<ImmutableDictionary<string, string>?>( owner );

    public Task<PdfReferenceRegion?> PdfRegionAsync( Window owner, PdfReferenceRegion current, int pages )
        => new PdfRegionDialog( current, pages ).ShowDialog<PdfReferenceRegion?>( owner );

    public Task<ValidationProfile?> ValidationProfileAsync( Window owner, ValidationProfile current )
        => new ValidationProfileDialog( current ).ShowDialog<ValidationProfile?>( owner );

    public Task<MetadataForm?> MetadataAsync( Window owner, MetadataForm current )
        => new MetadataDialog( current ).ShowDialog<MetadataForm?>( owner );

    public Task<TocForm?> TableOfContentsAsync( Window owner, TocDialogRequest request )
        => new TableOfContentsDialog( request ).ShowDialog<TocForm?>( owner );

    public Task<ImmutableArray<ElementAttribute>?> AttributesAsync( Window owner, AttributeDialogRequest request )
        => new AttributesDialog( request ).ShowDialog<ImmutableArray<ElementAttribute>?>( owner );

    public Task<FileNameChoice?> FileNameAsync( Window owner, FileNameRequest request )
        => new FileNameDialog( request ).ShowDialog<FileNameChoice?>( owner );

    public Task SourceComparisonAsync( Window owner, ImmutableArray<SourceFileComparison> files ) => new SourceComparisonDialog( files ).ShowDialog( owner );

    public Task<InspectionSource?> ComparisonDetailsAsync( Window owner, ComparisonDetails report ) => new ComparisonDetailsDialog( report ).ShowDialog<InspectionSource?>( owner );

    public Task<StructureOverviewChoice?> StructureOverviewAsync( Window owner, StructureOverviewRequest request ) => new StructureOverviewDialog( request ).ShowDialog<StructureOverviewChoice?>( owner );

    public Task<DictionaryLookupChoice?> DictionaryLookupAsync( Window owner, DictionaryLookupRequest request ) => new DictionaryLookupDialog( request ).ShowDialog<DictionaryLookupChoice?>( owner );

    public Task<ReferenceLocation?> ReferenceUsageAsync( Window owner, ReferenceUsage usage ) => new References.ReferenceUsageDialog( usage ).ShowDialog<ReferenceLocation?>( owner );

    public Task<Guid?> SourceCoordinatesAsync( Window owner, Coordinates.SourceCoordinateWorkbench workbench ) => new Coordinates.SourceCoordinatesDialog( workbench ).ShowDialog<Guid?>( owner );

    public Task<Coordinates.EditionComparisonChoice?> EditionComparisonAsync( Window owner, Coordinates.EditionComparisonWorkbench workbench ) =>
        new Coordinates.EditionComparisonDialog( workbench ).ShowDialog<Coordinates.EditionComparisonChoice?>( owner );

    public Task<Coordinates.ReferenceLocatorChoice?> ReferenceLocatorsAsync( Window owner, Coordinates.ReferenceLocatorWorkbench workbench ) =>
        new Coordinates.ReferenceLocatorDialog( workbench ).ShowDialog<Coordinates.ReferenceLocatorChoice?>( owner );

    public Task<string?> PublicationReadinessAsync( Window owner, PublicationReadiness readiness ) => new PublicationReadinessDialog( readiness ).ShowDialog<string?>( owner );

    public async Task<PrintPreflightChoice> PrintPreflightAsync( Window owner, PrintPreflightReport report ) =>
        await new PrintPreflightDialog( report ).ShowDialog<PrintPreflightChoice?>( owner ) ?? new( PrintPreflightAction.Close );

    public async Task<bool> ReviewBatchAsync( Window owner, ReviewBatchRequest request ) => await new ReviewBatchDialog( request ).ShowDialog<bool?>( owner ) == true;

    public async Task<RecoveryDecision> RecoveryAsync( Window owner, IReadOnlyList<RecoveryVersion> versions )
        => await new RecoveryDialog( versions ).ShowDialog<RecoveryDecision?>( owner ) ?? new( RecoveryAction.Later );
}
