using Vipl.BookProof.App.Dialogs.Coordinates;
using Vipl.BookProof.App.Dialogs.References;

namespace Vipl.BookProof.App.Dialogs;

/// <summary>Modal editors whose result a source, view, style or PDF command applies after its target is checked again.</summary>
internal interface IStudioDialogs
{
    Task<SourceCleanupPreview?> CleanupAsync( Window owner, string source );

    Task<string?> SourceTagAsync( Window owner, bool wrap );

    Task<LinkEdit?> LinkAsync( Window owner, LinkDialogRequest request );

    Task<ImageDialogChoice?> ImageAsync( Window owner, ImageDialogRequest request );

    Task<TableEdit?> TableAsync( Window owner, SourceTableTarget target, TableOperation initial );

    Task<FootnoteEdit?> FootnoteAsync( Window owner, SourceFootnoteTarget target, bool canSet );

    Task<PageMarkerEdit?> PageMarkerAsync( Window owner, SourcePageMarkerTarget target, bool canSet );

    Task<PasteMode?> PasteAsync( Window owner, SanitizedClipboard content );

    Task<TypographyPreview?> TypographyAsync( Window owner, TypographyDialogRequest request );

    /// <summary>The edited text transform rules and the accepted changes of their current dry run, or null when cancelled.</summary>
    Task<TransformRulesChoice?> TransformRulesAsync( Window owner, TransformRulesRequest request );

    /// <summary>Edits the ordered CSS transform rules and reviews their dry run; null when cancelled.</summary>
    Task<CssRulesChoice?> CssRulesAsync( Window owner, CssRulesRequest request );

    /// <summary>Edits the ordered HTML transform rules and reviews their dry run; null when cancelled.</summary>
    Task<HtmlRulesChoice?> HtmlRulesAsync( Window owner, HtmlRulesRequest request );

    Task<HtmlMovePreview?> MoveElementsAsync( Window owner, MoveElementsRequest request );

    /// <summary>Reviews one text normalization of the Revision; the accepted changes of a current preview, or null when cancelled.</summary>
    Task<PreparationSelection<TextNormalizationOptions, TextNormalizationFinding>?> TextNormalizationAsync( Window owner, TextNormalizationRequest request );

    /// <summary>Reviews the opt-in OCR heuristics over the Revision; the accepted proposals of a current preview, or null when cancelled.</summary>
    Task<PreparationSelection<OcrHeuristicOptions, HeuristicProposal>?> OcrHeuristicsAsync( Window owner, OcrHeuristicsRequest request );

    /// <summary>Reviews the print output's structure settings over the Revision; the settings of a current preview, or null when cancelled.</summary>
    Task<StructureReviewOptions?> StructureDetectionAsync( Window owner, StructureDetectionRequest request );

    Task<HistoryDirection?> HistoryAsync( Window owner, HistoryOverview overview );

    Task<StyleUse?> StyleUsageAsync( Window owner, string title, IReadOnlyList<StyleUsageEntry> usage, string? selectedStyleId );

    /// <summary>Shows the classes of the book; the result is the rule or use to open, or null.</summary>
    Task<StyleInventoryChoice?> StyleInventoryAsync( Window owner, StyleInventoryRequest request );

    Task<UnusedStyleRemoval?> UnusedStylesAsync( Window owner, UnusedStyles unused );

    Task<BookCoverChoice?> BookCoverAsync( Window owner, BookCoverState state );

    /// <summary>The edited manifest items, or null when cancelled.</summary>
    Task<ImmutableArray<ManifestItem>?> ManifestAsync( Window owner, ManifestForm form );

    /// <summary>The edited page list, or null when cancelled.</summary>
    Task<ImmutableArray<PageListEntry>?> PageListAsync( Window owner, PageListDialogRequest request );

    /// <summary>The reference keys excluded from renumbering, or null when cancelled.</summary>
    Task<ImmutableHashSet<string>?> FootnoteNumberingAsync( Window owner, Func<IReadOnlySet<string>, FootnoteNumberingPreview> preview );

    Task<string?> RenameStyleAsync( Window owner, NamedStyle style );

    Task<string?> RenameBookDesignAsync( Window owner, BookTheme design );

    /// <summary>The name for a saved layout, or null when cancelled.</summary>
    Task<string?> LayoutNameAsync( Window owner, LayoutNameRequest request );

    /// <summary>Edits a workspace definition; null when cancelled.</summary>
    Task<CustomWorkspace?> WorkspaceDesignAsync( Window owner, WorkspaceDesignRequest request );

    Task<string?> BookmarkNameAsync( Window owner, BookBookmark bookmark );

    /// <summary>The index of the chosen source page, or null when cancelled.</summary>
    Task<int?> SourcePageAsync( Window owner, SourcePageRequest request );

    /// <summary>The edited list of saved layouts, or null when cancelled.</summary>
    Task<ImmutableArray<NamedWorkspaceLayout>?> ManageLayoutsAsync( Window owner, LayoutNameRequest request, Func<WorkspaceLayoutKind, string> kindTitle );

    /// <summary>The named custom palette to save, or null when cancelled.</summary>
    Task<BookDesignPalette?> CustomBookPaletteAsync( Window owner, IReadOnlyList<string> initial, IReadOnlyCollection<string> takenNames );

    /// <summary>The chosen book palette key, or null when cancelled.</summary>
    Task<string?> ChooseBookPaletteAsync( Window owner, IReadOnlyList<ViewChoice<string>> palettes );

    /// <summary>The confirmed index term, or null when cancelled.</summary>
    Task<string?> IndexEntryAsync( Window owner, SourceIndexTarget target );

    Task<AnnotationNoteChoice?> AnnotationNoteAsync( Window owner, string excerpt, string? note, string color );

    Task<AccessibilityFinding?> AccessibilityFindingsAsync( Window owner, IReadOnlyList<AccessibilityFinding> findings );

    /// <summary>The records and placement of a new citation at the described position, or null when cancelled.</summary>
    Task<CitationInsertChoice?> CitationInsertAsync( Window owner, CitationInsertionContext context );

    Task<CitationItem[]?> CitationLinkAsync( Window owner, CitationLinkTarget target, IReadOnlyList<BibliographicItem> records );

    Task<CitationItem[]?> CitationEditAsync( Window owner, CitationOccurrence occurrence, IReadOnlyList<BibliographicItem> records );

    Task<CitationUnlinkScope?> UnlinkCitationsAsync( Window owner, IReadOnlyDictionary<CitationUnlinkScope, ImmutableArray<CitationOccurrence>> scopes, CitationUnlinkScope initial );

    /// <summary>The chosen cross-reference link, or null when cancelled.</summary>
    Task<string?> CrossReferenceAsync( Window owner, IReadOnlyList<CrossReferenceTarget> targets );

    /// <summary>Whether the first copied row becomes headers, or null when the table is not inserted.</summary>
    Task<bool?> ClipboardTableAsync( Window owner, ClipboardTable table );

    /// <summary>Whether the previewed design import was confirmed.</summary>
    Task<bool> ImportBookDesignAsync( Window owner, BookDesignImport import );

    Task<int?> TocLevelAsync( Window owner );

    Task<string?> AnchorAsync( Window owner, string path, ImmutableHashSet<string> usedIds, string suggested );

    Task<ImmutableArray<string>?> StyleExportAsync( Window owner, IReadOnlyList<NamedStyle> styles );

    Task<ImmutableArray<StyleImportAction>?> StyleImportAsync( Window owner, ImmutableArray<StyleImportEntry> entries );

    Task<StyleMergeChoice?> StyleMergeAsync( Window owner, StyleCatalogRequest catalog, ImmutableArray<ImmutableArray<NamedStyle>> candidates, Func<string, IReadOnlyCollection<string>, StyleMergePreview> preview );

    Task<StyleReplacementChoice?> StyleReplacementAsync( Window owner, StyleCatalogRequest catalog, string? activePath, Func<string, string, string?, StyleReplacementPreview> preview );

    Task<StyleFromSelectionChoice?> StyleFromSelectionAsync( Window owner, StyleSeed seed, string suggestedName );

    Task<PendingDraftChoice?> PendingDraftsAsync( Window owner, PendingChanges changes, string? activePath );

    Task<LanguageSetting?> LanguageAsync( Window owner, string path, SourceLanguageTarget target, bool canSet );

    Task<SourceLineChoice?> SourceLineAsync( Window owner, string path, int[] lengths, SourceLineChoice current );

    Task<SourceViewChoice?> SourceViewAsync( Window owner, SourceViewChoice current );

    Task<PresentationChoice?> PresentationAsync( Window owner, DocumentPresentation paper, double zoom );

    Task<NamedStyle?> StyleAsync( Window owner, NamedStyle style, bool create, StyleEditorContext? context = null );

    Task<ReadingPreferences?> ReadingAsync( Window owner, ReadingPreferences current, DocumentPresentation book );

    Task<string?> ColorAsync( Window owner );

    Task<BookTheme?> DesignDefinitionAsync( Window owner, BookTheme initial, bool create );

    Task<BookThemeChange?> BookThemesAsync( Window owner, BookThemeRequest request );

    Task<StyleOptimizationSettings?> StyleOptimizationOptionsAsync( Window owner, bool currentAvailable, bool selectionAvailable );

    Task<StyleOptimizationChoice?> StyleOptimizationPreviewAsync( Window owner, StyleOptimizationPreview preview );

    Task<ImmutableDictionary<string, string>?> ParagraphFormattingAsync( Window owner, ParagraphFormatRequest request );

    Task<ImmutableDictionary<string, string>?> StyleUpdateAsync( Window owner, StyleUpdatePreview preview );

    Task<PdfReferenceRegion?> PdfRegionAsync( Window owner, PdfReferenceRegion current, int pages );

    /// <summary>Edits the active validation profile; null leaves it unchanged.</summary>
    Task<ValidationProfile?> ValidationProfileAsync( Window owner, ValidationProfile current );

    Task<MetadataForm?> MetadataAsync( Window owner, MetadataForm current );

    Task<TocForm?> TableOfContentsAsync( Window owner, TocDialogRequest request );

    Task<ImmutableArray<ElementAttribute>?> AttributesAsync( Window owner, AttributeDialogRequest request );

    Task<FileNameChoice?> FileNameAsync( Window owner, FileNameRequest request );

    Task SourceComparisonAsync( Window owner, ImmutableArray<SourceFileComparison> files );

    Task<InspectionSource?> ComparisonDetailsAsync( Window owner, ComparisonDetails report );

    /// <summary>Shows the preflight of a print; true when its report should be saved.</summary>
    Task<PrintPreflightChoice> PrintPreflightAsync( Window owner, PrintPreflightReport report );

    /// <summary>Shows the contents, spine and manifest as linked lists; the node to open or the command to run, or null.</summary>
    Task<StructureOverviewChoice?> StructureOverviewAsync( Window owner, StructureOverviewRequest request );

    /// <summary>Looks a word up in the imported dictionaries; a request to add or remove a dictionary, or null when closed.</summary>
    Task<DictionaryLookupChoice?> DictionaryLookupAsync( Window owner, DictionaryLookupRequest request );

    /// <summary>Shows the library's records with the places that cite them; the place to open, or null.</summary>
    Task<ReferenceLocation?> ReferenceUsageAsync( Window owner, ReferenceUsage usage );

    /// <summary>Captures and verifies source coordinates through the workbench (#607); the coordinate to show, or null.</summary>
    Task<Guid?> SourceCoordinatesAsync( Window owner, SourceCoordinateWorkbench workbench );

    Task<ReferenceLocatorChoice?> ReferenceLocatorsAsync( Window owner, ReferenceLocatorWorkbench workbench );

    /// <summary>Compares editions by canonical references and correspondences (#609); the matches to show, or null.</summary>
    Task<EditionComparisonChoice?> EditionComparisonAsync( Window owner, EditionComparisonWorkbench workbench );

    /// <summary>Shows the publication dashboard; the identifier of the command to run next, or null.</summary>
    Task<string?> PublicationReadinessAsync( Window owner, PublicationReadiness readiness );

    Task<bool> ReviewBatchAsync( Window owner, ReviewBatchRequest request );

    /// <summary>Asks which recovery version to restore, whether to discard them all, or to decide at a later start.</summary>
    Task<RecoveryDecision> RecoveryAsync( Window owner, IReadOnlyList<RecoveryVersion> versions );
}
