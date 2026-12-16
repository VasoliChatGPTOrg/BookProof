using Vipl.BookProof.BlockEditing;
using Vipl.BookProof.DocumentSurfaces;
using Vipl.BookProof.EpubNavigation;
using Vipl.BookProof.Lexicon;
using Vipl.BookProof.ReviewEngine;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Shell;

namespace Vipl.BookProof.App.Tests;

/// <summary>Answers individual editors for one test window and shows the real dialogs for the rest.</summary>
internal sealed class ScriptedDialogs( IWorkspaceStorage storage ) : IStudioDialogs, IReferenceDialogs, IDictionaryLookupDialogs
{
    private readonly IStudioDialogs _native = new StudioDialogs( storage );
    private readonly ReferenceDialogs _references = new( storage );
    private readonly DictionaryLookupDialogs _dictionaryLookup = new();

    // #649 and #651. Unscripted module dialogs still use the real host for the requested window.
    public Task<TResult> ShowAsync<TResult>( Window owner, DialogView view ) => _native.ShowAsync<TResult>( owner, view );

    public ImageFiles Images => _native.Images;
    public string NormalizationTitle => _native.NormalizationTitle;
    public OcrHeuristicsLabels OcrLabels => _native.OcrLabels;
    public StructureDetectionLabels StructureLabels => _native.StructureLabels;

    public PublicationTargets TargetsFor( Window owner ) => _native.TargetsFor( owner );

    /// <summary>The answer of an editor that is confirmed exactly as it was offered.</summary>
    internal static Task<T?> Unchanged<T>( T offered ) where T : class => Task.FromResult<T?>( offered );

    internal Func<string, Task<SourceCleanupPreview?>>? Cleanup { get; set; }
    internal Func<bool, Task<string?>>? SourceTag { get; set; }
    internal Func<LinkDialogRequest, Task<LinkEdit?>>? Link { get; set; }
    internal Func<ImageDialogRequest, Task<ImageDialogChoice?>>? Image { get; set; }
    internal Func<SourceTableTarget, TableOperation, Task<TableEdit?>>? Table { get; set; }
    internal Func<SourceFootnoteTarget, bool, Task<FootnoteEdit?>>? Footnote { get; set; }
    internal Func<SourceLanguageTarget, Task<LanguageSetting?>>? Language { get; set; }
    internal Func<SourceLineChoice, Task<SourceLineChoice?>>? SourceLine { get; set; }
    internal Func<SourceViewChoice, Task<SourceViewChoice?>>? SourceView { get; set; }
    internal Func<DocumentPresentation, double, Task<PresentationChoice?>>? Presentation { get; set; }
    internal Func<NamedStyle, Task<NamedStyle?>>? Style { get; set; }
    internal Func<BookThemeRequest, Task<BookThemeChange?>>? BookThemes { get; set; }
    internal Func<bool, bool, Task<StyleOptimizationSettings?>>? StyleOptimizationOptions { get; set; }
    internal Func<StyleOptimizationPreview, Task<StyleOptimizationChoice?>>? StyleOptimizationPreview { get; set; }
    internal Func<ParagraphFormatRequest, Task<ImmutableDictionary<string, string>?>>? ParagraphFormatting { get; set; }
    internal Func<StyleUpdatePreview, Task<ImmutableDictionary<string, string>?>>? StyleUpdate { get; set; }
    internal Func<PdfReferenceRegion, Task<PdfReferenceRegion?>>? PdfRegion { get; set; }

    public Task<SourceCleanupPreview?> CleanupAsync( Window owner, string source ) => Cleanup?.Invoke( source ) ?? _native.CleanupAsync( owner, source );

    public Task<string?> SourceTagAsync( Window owner, bool wrap ) => SourceTag?.Invoke( wrap ) ?? _native.SourceTagAsync( owner, wrap );

    public Task<LinkEdit?> LinkAsync( Window owner, LinkDialogRequest request ) => Link?.Invoke( request ) ?? _native.LinkAsync( owner, request );

    public Task<ImageDialogChoice?> ImageAsync( Window owner, ImageDialogRequest request ) => Image?.Invoke( request ) ?? _native.ImageAsync( owner, request );

    public Task<TableEdit?> TableAsync( Window owner, SourceTableTarget target, TableOperation initial ) => Table?.Invoke( target, initial ) ?? _native.TableAsync( owner, target, initial );

    public Task<FootnoteEdit?> FootnoteAsync( Window owner, SourceFootnoteTarget target, bool canSet ) => Footnote?.Invoke( target, canSet ) ?? _native.FootnoteAsync( owner, target, canSet );

    public Func<SourcePageMarkerTarget, bool, Task<PageMarkerEdit?>>? PageMarker { get; set; }

    public Task<PageMarkerEdit?> PageMarkerAsync( Window owner, SourcePageMarkerTarget target, bool canSet ) => PageMarker?.Invoke( target, canSet ) ?? _native.PageMarkerAsync( owner, target, canSet );

    public Func<SanitizedClipboard, Task<PasteMode?>>? Paste { get; set; }

    public Task<PasteMode?> PasteAsync( Window owner, SanitizedClipboard content ) => Paste?.Invoke( content ) ?? _native.PasteAsync( owner, content );

    public Func<TypographyDialogRequest, Task<TypographyPreview?>>? Typography { get; set; }

    public Task<TypographyPreview?> TypographyAsync( Window owner, TypographyDialogRequest request ) => Typography?.Invoke( request ) ?? _native.TypographyAsync( owner, request );

    public Task<TransformRulesChoice?> TransformRulesAsync( Window owner, TransformRulesRequest request ) => _native.TransformRulesAsync( owner, request );

    public Task<CssRulesChoice?> CssRulesAsync( Window owner, CssRulesRequest request ) => _native.CssRulesAsync( owner, request );

    public Task<HtmlRulesChoice?> HtmlRulesAsync( Window owner, HtmlRulesRequest request ) => _native.HtmlRulesAsync( owner, request );

    public Task<HtmlMovePreview?> MoveElementsAsync( Window owner, MoveElementsRequest request ) => _native.MoveElementsAsync( owner, request );

    public Task<PreparationSelection<TextNormalizationOptions, TextNormalizationFinding>?> TextNormalizationAsync( Window owner, TextNormalizationRequest request ) =>
        _native.TextNormalizationAsync( owner, request );

    public Task<PreparationSelection<OcrHeuristicOptions, HeuristicProposal>?> OcrHeuristicsAsync( Window owner, OcrHeuristicsRequest request ) =>
        _native.OcrHeuristicsAsync( owner, request );

    public Task<StructureReviewOptions?> StructureDetectionAsync( Window owner, StructureDetectionRequest request ) => _native.StructureDetectionAsync( owner, request );

    public Func<HistoryOverview, Task<HistoryDirection?>>? History { get; set; }

    public Task<HistoryDirection?> HistoryAsync( Window owner, HistoryOverview overview ) => History?.Invoke( overview ) ?? _native.HistoryAsync( owner, overview );

    public Func<IReadOnlyList<StyleUsageEntry>, Task<StyleUse?>>? StyleUsage { get; set; }

    public Task<StyleUse?> StyleUsageAsync( Window owner, string title, IReadOnlyList<StyleUsageEntry> usage, string? selectedStyleId )
        => StyleUsage?.Invoke( usage ) ?? _native.StyleUsageAsync( owner, title, usage, selectedStyleId );

    public Func<StyleInventoryRequest, Task<StyleInventoryChoice?>>? StyleInventory { get; set; }

    public Task<StyleInventoryChoice?> StyleInventoryAsync( Window owner, StyleInventoryRequest request ) => StyleInventory?.Invoke( request ) ?? _native.StyleInventoryAsync( owner, request );

    public Func<UnusedStyles, Task<UnusedStyleRemoval?>>? UnusedStyles { get; set; }

    public Task<UnusedStyleRemoval?> UnusedStylesAsync( Window owner, UnusedStyles unused ) => UnusedStyles?.Invoke( unused ) ?? _native.UnusedStylesAsync( owner, unused );

    public Func<Func<IReadOnlySet<string>, FootnoteNumberingPreview>, Task<ImmutableHashSet<string>?>>? FootnoteNumbering { get; set; }

    public Func<PageListDialogRequest, Task<ImmutableArray<PageListEntry>?>>? PageList { get; set; }

    public Func<BookCoverState, Task<BookCoverChoice?>>? BookCover { get; set; }

    public Func<ManifestForm, Task<ImmutableArray<ManifestItem>?>>? Manifest { get; set; }

    public Task<ImmutableArray<ManifestItem>?> ManifestAsync( Window owner, ManifestForm form ) => Manifest?.Invoke( form ) ?? _native.ManifestAsync( owner, form );

    public Task<BookCoverChoice?> BookCoverAsync( Window owner, BookCoverState state ) => BookCover?.Invoke( state ) ?? _native.BookCoverAsync( owner, state );

    public Task<ImmutableArray<PageListEntry>?> PageListAsync( Window owner, PageListDialogRequest request ) => PageList?.Invoke( request ) ?? _native.PageListAsync( owner, request );

    public Task<ImmutableHashSet<string>?> FootnoteNumberingAsync( Window owner, Func<IReadOnlySet<string>, FootnoteNumberingPreview> preview )
        => FootnoteNumbering?.Invoke( preview ) ?? _native.FootnoteNumberingAsync( owner, preview );

    public Func<NamedStyle, Task<string?>>? RenameStyle { get; set; }

    public Task<string?> RenameStyleAsync( Window owner, NamedStyle style ) => RenameStyle?.Invoke( style ) ?? _native.RenameStyleAsync( owner, style );

    public Func<BookTheme, Task<string?>>? RenameBookDesign { get; set; }

    public Func<WorkspaceDesignRequest, Task<CustomWorkspace?>>? WorkspaceDesign { get; set; }

    public Task<CustomWorkspace?> WorkspaceDesignAsync( Window owner, WorkspaceDesignRequest request ) => WorkspaceDesign?.Invoke( request ) ?? _native.WorkspaceDesignAsync( owner, request );

    public Func<LayoutNameRequest, Task<string?>>? LayoutName { get; set; }

    public Task<string?> LayoutNameAsync( Window owner, LayoutNameRequest request ) => LayoutName?.Invoke( request ) ?? _native.LayoutNameAsync( owner, request );

    public Func<BookBookmark, Task<string?>>? BookmarkName { get; set; }

    public Task<string?> BookmarkNameAsync( Window owner, BookBookmark bookmark ) => BookmarkName?.Invoke( bookmark ) ?? _native.BookmarkNameAsync( owner, bookmark );

    public Func<SourcePageRequest, Task<int?>>? SourcePage { get; set; }

    public Task<int?> SourcePageAsync( Window owner, SourcePageRequest request ) => SourcePage?.Invoke( request ) ?? _native.SourcePageAsync( owner, request );

    public Func<LayoutNameRequest, Task<ImmutableArray<NamedWorkspaceLayout>?>>? ManageLayouts { get; set; }

    public Task<ImmutableArray<NamedWorkspaceLayout>?> ManageLayoutsAsync( Window owner, LayoutNameRequest request, Func<WorkspaceLayoutKind, string> kindTitle )
        => ManageLayouts?.Invoke( request ) ?? _native.ManageLayoutsAsync( owner, request, kindTitle );

    public Func<BookDesignImport, Task<bool>>? ImportBookDesign { get; set; }

    public Func<ClipboardTable, Task<bool?>>? ClipboardTable { get; set; }

    public Func<IReadOnlyList<CrossReferenceTarget>, Task<string?>>? CrossReference { get; set; }

    public Func<SourceIndexTarget, Task<string?>>? IndexEntry { get; set; }
    public Func<CitationLinkTarget, IReadOnlyList<BibliographicItem>, Task<CitationItem[]?>>? CitationLink { get; set; }
    public Func<CitationInsertionContext, Task<CitationInsertChoice?>>? CitationInsert { get; set; }
    public Func<IReadOnlyList<AccessibilityAuditFinding>, Task<AccessibilityAuditFinding?>>? AccessibilityFindings { get; set; }
    public Func<string, string?, string, Task<AnnotationNoteChoice?>>? AnnotationNote { get; set; }

    public Func<IReadOnlyList<ViewChoice<string>>, Task<string?>>? BookPalette { get; set; }

    public Func<IReadOnlyCollection<string>, Task<BookDesignPalette?>>? CustomBookPalette { get; set; }

    public Task<BookDesignPalette?> CustomBookPaletteAsync( Window owner, IReadOnlyList<string> initial, IReadOnlyCollection<string> takenNames )
        => CustomBookPalette?.Invoke( takenNames ) ?? _native.CustomBookPaletteAsync( owner, initial, takenNames );

    public Task<string?> ChooseBookPaletteAsync( Window owner, IReadOnlyList<ViewChoice<string>> palettes )
        => BookPalette?.Invoke( palettes ) ?? _native.ChooseBookPaletteAsync( owner, palettes );

    public Task<string?> IndexEntryAsync( Window owner, SourceIndexTarget target ) => IndexEntry?.Invoke( target ) ?? _native.IndexEntryAsync( owner, target );

    public Task<AnnotationNoteChoice?> AnnotationNoteAsync( Window owner, string excerpt, string? note, string color )
        => AnnotationNote?.Invoke( excerpt, note, color ) ?? _native.AnnotationNoteAsync( owner, excerpt, note, color );

    public Task<AccessibilityAuditFinding?> AccessibilityFindingsAsync( Window owner, FindingsSnapshot audit )
        => AccessibilityFindings?.Invoke( [ .. audit.Findings.Cast<AccessibilityAuditFinding>() ] ) ?? _native.AccessibilityFindingsAsync( owner, audit );

    internal Func<ReferenceImportPreview?, Task<ReferenceImportScope?>>? ReferenceDestination { get; set; }

    public Task<ReferenceImportScope?> ImportReferencesAsync( Window owner, string filename, ReferenceImportPreview local, ReferenceImportPreview? project )
        => ReferenceDestination?.Invoke( project ) ?? _references.ImportReferencesAsync( owner, filename, local, project );

    public Task<CitationStyleChoice?> CitationStyleAsync( Window owner, CitationStyleOptions options )
        => _references.CitationStyleAsync( owner, options );

    public Task<bool?> RefreshCitationsAsync( Window owner, CitationRefreshPlan plan )
        => _references.RefreshCitationsAsync( owner, plan );

    public Task<string?> BibliographyHeadingAsync( Window owner, GeneratedBibliography preview, string intro, int citations )
        => _references.BibliographyHeadingAsync( owner, preview, intro, citations );

    public Task<BibliographySettings?> BibliographySettingsAsync( Window owner, BibliographySettings saved, CitationStyleResolution style, ImmutableArray<BibliographicItem> records )
        => _references.BibliographySettingsAsync( owner, saved, style, records );

    public Task<CitationInsertChoice?> CitationInsertAsync( Window owner, CitationInsertionContext context )
        => CitationInsert?.Invoke( context ) ?? _references.CitationInsertAsync( owner, context );

    public Task<CitationItem[]?> CitationLinkAsync( Window owner, CitationLinkTarget target, IReadOnlyList<BibliographicItem> records )
        => CitationLink?.Invoke( target, records ) ?? _references.CitationLinkAsync( owner, target, records );

    public Task<CitationItem[]?> CitationEditAsync( Window owner, CitationOccurrence occurrence, IReadOnlyList<BibliographicItem> records )
        => _references.CitationEditAsync( owner, occurrence, records );

    public Task<CitationUnlinkScope?> UnlinkCitationsAsync( Window owner, IReadOnlyDictionary<CitationUnlinkScope, ImmutableArray<CitationOccurrence>> scopes, CitationUnlinkScope initial )
        => _references.UnlinkCitationsAsync( owner, scopes, initial );

    public Task<string?> CrossReferenceAsync( Window owner, IReadOnlyList<CrossReferenceTarget> targets )
        => CrossReference?.Invoke( targets ) ?? _native.CrossReferenceAsync( owner, targets );

    public Task<bool?> ClipboardTableAsync( Window owner, ClipboardTable table ) => ClipboardTable?.Invoke( table ) ?? _native.ClipboardTableAsync( owner, table );

    public Task<bool> ImportBookDesignAsync( Window owner, BookDesignImport import ) => ImportBookDesign?.Invoke( import ) ?? _native.ImportBookDesignAsync( owner, import );

    public Task<string?> RenameBookDesignAsync( Window owner, BookTheme design ) => RenameBookDesign?.Invoke( design ) ?? _native.RenameBookDesignAsync( owner, design );

    public Func<Task<int?>>? TocLevel { get; set; }

    public Task<int?> TocLevelAsync( Window owner ) => TocLevel?.Invoke() ?? _native.TocLevelAsync( owner );

    public Func<ImmutableHashSet<string>, string, Task<string?>>? Anchor { get; set; }

    public Task<string?> AnchorAsync( Window owner, string path, ImmutableHashSet<string> usedIds, string suggested )
        => Anchor?.Invoke( usedIds, suggested ) ?? _native.AnchorAsync( owner, path, usedIds, suggested );

    public Func<IReadOnlyList<NamedStyle>, Task<ImmutableArray<string>?>>? StyleExport { get; set; }

    public Task<ImmutableArray<string>?> StyleExportAsync( Window owner, IReadOnlyList<NamedStyle> styles ) => StyleExport?.Invoke( styles ) ?? _native.StyleExportAsync( owner, styles );

    public Func<ImmutableArray<StyleImportEntry>, Task<ImmutableArray<StyleImportAction>?>>? StyleImport { get; set; }

    public Task<ImmutableArray<StyleImportAction>?> StyleImportAsync( Window owner, ImmutableArray<StyleImportEntry> entries ) => StyleImport?.Invoke( entries ) ?? _native.StyleImportAsync( owner, entries );

    public Func<ImmutableArray<ImmutableArray<NamedStyle>>, Func<string, IReadOnlyCollection<string>, StyleMergePreview>, Task<StyleMergeChoice?>>? StyleMerge { get; set; }

    public Task<StyleMergeChoice?> StyleMergeAsync( Window owner, StyleCatalogRequest catalog, ImmutableArray<ImmutableArray<NamedStyle>> candidates, Func<string, IReadOnlyCollection<string>, StyleMergePreview> preview )
        => StyleMerge?.Invoke( candidates, preview ) ?? _native.StyleMergeAsync( owner, catalog, candidates, preview );

    public Func<Func<string, string, string?, StyleReplacementPreview>, Task<StyleReplacementChoice?>>? StyleReplacement { get; set; }

    public Task<StyleReplacementChoice?> StyleReplacementAsync( Window owner, StyleCatalogRequest catalog, string? activePath, Func<string, string, string?, StyleReplacementPreview> preview )
        => StyleReplacement?.Invoke( preview ) ?? _native.StyleReplacementAsync( owner, catalog, activePath, preview );

    public Func<StyleSeed, Task<StyleFromSelectionChoice?>>? StyleFromSelection { get; set; }

    public Task<StyleFromSelectionChoice?> StyleFromSelectionAsync( Window owner, StyleSeed seed, string suggestedName )
        => StyleFromSelection?.Invoke( seed ) ?? _native.StyleFromSelectionAsync( owner, seed, suggestedName );

    public Func<PendingChanges, string?, Task<PendingDraftChoice?>>? PendingDrafts { get; set; }

    public Task<PendingDraftChoice?> PendingDraftsAsync( Window owner, PendingChanges changes, string? activePath ) => PendingDrafts?.Invoke( changes, activePath ) ?? _native.PendingDraftsAsync( owner, changes, activePath );

    public Task<LanguageSetting?> LanguageAsync( Window owner, string path, SourceLanguageTarget target, bool canSet )
        => Language?.Invoke( target ) ?? _native.LanguageAsync( owner, path, target, canSet );

    public Task<SourceLineChoice?> SourceLineAsync( Window owner, string path, int[] lengths, SourceLineChoice current )
        => SourceLine?.Invoke( current ) ?? _native.SourceLineAsync( owner, path, lengths, current );

    public Task<SourceViewChoice?> SourceViewAsync( Window owner, SourceViewChoice current ) => SourceView?.Invoke( current ) ?? _native.SourceViewAsync( owner, current );

    public Task<PresentationChoice?> PresentationAsync( Window owner, DocumentPresentation paper, double zoom )
        => Presentation?.Invoke( paper, zoom ) ?? _native.PresentationAsync( owner, paper, zoom );

    internal StyleEditorContext? StyleContext { get; private set; }

    public Task<NamedStyle?> StyleAsync( Window owner, NamedStyle style, bool create, StyleEditorContext? context = null )
    {
        StyleContext = context;
        return Style?.Invoke( style ) ?? _native.StyleAsync( owner, style, create, context );
    }

    public Func<ReadingPreferences, DocumentPresentation, Task<ReadingPreferences?>>? Reading { get; set; }

    public Task<ReadingPreferences?> ReadingAsync( Window owner, ReadingPreferences current, DocumentPresentation book )
        => Reading?.Invoke( current, book ) ?? _native.ReadingAsync( owner, current, book );

    public Task<string?> ColorAsync( Window owner ) => _native.ColorAsync( owner );

    public Func<BookTheme, bool, Task<BookTheme?>>? DesignDefinition { get; set; }

    public Task<BookTheme?> DesignDefinitionAsync( Window owner, BookTheme initial, bool create )
        => DesignDefinition?.Invoke( initial, create ) ?? _native.DesignDefinitionAsync( owner, initial, create );

    public Task<BookThemeChange?> BookThemesAsync( Window owner, BookThemeRequest request )
        => BookThemes?.Invoke( request ) ?? _native.BookThemesAsync( owner, request );

    public Task<StyleOptimizationSettings?> StyleOptimizationOptionsAsync( Window owner, bool currentAvailable, bool selectionAvailable )
        => StyleOptimizationOptions?.Invoke( currentAvailable, selectionAvailable ) ?? _native.StyleOptimizationOptionsAsync( owner, currentAvailable, selectionAvailable );

    public Task<StyleOptimizationChoice?> StyleOptimizationPreviewAsync( Window owner, StyleOptimizationPreview preview )
        => StyleOptimizationPreview?.Invoke( preview ) ?? _native.StyleOptimizationPreviewAsync( owner, preview );

    public Task<ImmutableDictionary<string, string>?> ParagraphFormattingAsync( Window owner, ParagraphFormatRequest request )
        => ParagraphFormatting?.Invoke( request ) ?? _native.ParagraphFormattingAsync( owner, request );

    public Task<ImmutableDictionary<string, string>?> StyleUpdateAsync( Window owner, StyleUpdatePreview preview )
        => StyleUpdate?.Invoke( preview ) ?? _native.StyleUpdateAsync( owner, preview );

    public Task<PdfReferenceRegion?> PdfRegionAsync( Window owner, PdfReferenceRegion current, int pages )
        => PdfRegion?.Invoke( current ) ?? _native.PdfRegionAsync( owner, current, pages );

    internal Func<ValidationProfile, Task<ValidationProfile?>>? Profile { get; set; }

    public Task<ValidationProfile?> ValidationProfileAsync( Window owner, ValidationProfile current ) => Profile?.Invoke( current ) ?? _native.ValidationProfileAsync( owner, current );

    internal Func<MetadataForm, Task<MetadataForm?>>? Metadata { get; set; }

    public Task<MetadataForm?> MetadataAsync( Window owner, MetadataForm current ) => Metadata?.Invoke( current ) ?? _native.MetadataAsync( owner, current );

    internal Func<TocDialogRequest, Task<TocForm?>>? Contents { get; set; }

    public Task<TocForm?> TableOfContentsAsync( Window owner, TocDialogRequest request ) => Contents?.Invoke( request ) ?? _native.TableOfContentsAsync( owner, request );

    internal Func<AttributeDialogRequest, Task<ImmutableArray<ElementAttribute>?>>? Attributes { get; set; }

    public Task<ImmutableArray<ElementAttribute>?> AttributesAsync( Window owner, AttributeDialogRequest request ) => Attributes?.Invoke( request ) ?? _native.AttributesAsync( owner, request );

    internal Func<FileNameRequest, Task<FileNameChoice?>>? FileName { get; set; }

    public Task<FileNameChoice?> FileNameAsync( Window owner, FileNameRequest request ) => FileName?.Invoke( request ) ?? _native.FileNameAsync( owner, request );

    internal Func<ImmutableArray<SourceFileComparison>, Task>? SourceComparison { get; set; }

    internal Func<ComparisonDetails, Task<InspectionSource?>>? ComparisonDetails { get; set; }

    internal Func<ReviewBatchRequest, Task<bool>>? ReviewBatch { get; set; }

    internal Func<StructureOverviewRequest, Task<StructureOverviewChoice?>>? StructureOverview { get; set; }

    public Task<StructureOverviewChoice?> StructureOverviewAsync( Window owner, StructureOverviewRequest request ) => StructureOverview?.Invoke( request ) ?? _native.StructureOverviewAsync( owner, request );

    internal Func<DictionaryLookupRequest, Task<DictionaryLookupChoice?>>? DictionaryLookup { get; set; }

    public Task<DictionaryLookupChoice?> DictionaryLookupAsync( IContentCommandHost host, DictionaryLookupRequest request ) => DictionaryLookup?.Invoke( request ) ?? _dictionaryLookup.DictionaryLookupAsync( host, request );

    internal Func<ReferenceUsage, Task<ReferenceLocation?>>? ReferenceUsage { get; set; }

    public Task<ReferenceLocation?> ReferenceUsageAsync( Window owner, ReferenceUsage usage ) => ReferenceUsage?.Invoke( usage ) ?? _references.ReferenceUsageAsync( owner, usage );

    internal Func<SourceCoordinateWorkbench, Task<Guid?>>? SourceCoordinates { get; set; }

    public Task<Guid?> SourceCoordinatesAsync( Window owner, SourceCoordinateWorkbench workbench ) => SourceCoordinates?.Invoke( workbench ) ?? _references.SourceCoordinatesAsync( owner, workbench );

    internal Func<ReferenceLocatorWorkbench, Task<ReferenceLocatorChoice?>>? ReferenceLocators { get; set; }

    public Task<ReferenceLocatorChoice?> ReferenceLocatorsAsync( Window owner, ReferenceLocatorWorkbench workbench ) =>
        ReferenceLocators?.Invoke( workbench ) ?? _references.ReferenceLocatorsAsync( owner, workbench );

    internal Func<EditionComparisonWorkbench, Task<EditionComparisonChoice?>>? EditionComparison { get; set; }

    public Task<EditionComparisonChoice?> EditionComparisonAsync( Window owner, EditionComparisonWorkbench workbench ) =>
        EditionComparison?.Invoke( workbench ) ?? _references.EditionComparisonAsync( owner, workbench );

    internal Func<PublicationReadiness, Task<string?>>? PublicationReadiness { get; set; }

    public Task<string?> PublicationReadinessAsync( Window owner, PublicationReadiness readiness ) => PublicationReadiness?.Invoke( readiness ) ?? _native.PublicationReadinessAsync( owner, readiness );

    internal Func<PrintPreflightReport, Task<PrintPreflightChoice>>? PrintPreflight { get; set; }

    public Task<PrintPreflightChoice> PrintPreflightAsync( Window owner, PrintPreflightReport report ) => PrintPreflight?.Invoke( report ) ?? _native.PrintPreflightAsync( owner, report );

    public Task<bool> ReviewBatchAsync( Window owner, ReviewBatchRequest request ) => ReviewBatch?.Invoke( request ) ?? _native.ReviewBatchAsync( owner, request );

    public Task<InspectionSource?> ComparisonDetailsAsync( Window owner, ComparisonDetails report ) => ComparisonDetails?.Invoke( report ) ?? _native.ComparisonDetailsAsync( owner, report );

    public Task SourceComparisonAsync( Window owner, ImmutableArray<SourceFileComparison> files ) => SourceComparison?.Invoke( files ) ?? _native.SourceComparisonAsync( owner, files );

    /// <summary>The recovery decision for the versions offered; by default the versions are kept for a later start.</summary>
    internal Func<IReadOnlyList<RecoveryVersion>, RecoveryDecision> Recovery { get; set; } = _ => new( RecoveryAction.Later );

    /// <summary>The versions each recovery prompt offered, in order.</summary>
    internal List<IReadOnlyList<RecoveryVersion>> RecoveryOffers { get; } = [];

    public Task<RecoveryDecision> RecoveryAsync( Window owner, IReadOnlyList<RecoveryVersion> versions )
    {
        RecoveryOffers.Add( versions );
        return Task.FromResult( Recovery( versions ) );
    }
}
