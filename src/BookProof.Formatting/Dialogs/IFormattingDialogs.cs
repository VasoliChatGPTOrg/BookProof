namespace Vipl.BookProof.Formatting;

/// <summary>Creates the Formatting views and requests their typed results from the current platform.</summary>
public interface IFormattingDialogs<in TOwner> : IDialogPresenter<TOwner>
{
    Task<TypographyPreview?> TypographyAsync( TOwner owner, TypographyDialogRequest request ) =>
        ShowAsync<TypographyPreview?>( owner, new TypographyDialog( request ) );

    Task<StyleUse?> StyleUsageAsync( TOwner owner, string title, IReadOnlyList<StyleUsageEntry> usage, string? selectedStyleId ) =>
        ShowAsync<StyleUse?>( owner, new StyleUsageDialog( title, usage, selectedStyleId ) );

    /// <summary>Shows the classes of the book; the result is the rule or use to open, or null.</summary>
    Task<StyleInventoryChoice?> StyleInventoryAsync( TOwner owner, StyleInventoryRequest request ) =>
        ShowAsync<StyleInventoryChoice?>( owner, new StyleInventoryDialog( request ) );

    Task<UnusedStyleRemoval?> UnusedStylesAsync( TOwner owner, UnusedStyles unused ) =>
        ShowAsync<UnusedStyleRemoval?>( owner, new UnusedStylesDialog( unused ) );

    Task<string?> RenameStyleAsync( TOwner owner, NamedStyle style ) =>
        ShowAsync<string?>( owner, new RenameStyleDialog( style ) );

    /// <summary>The named custom palette to save, or null when cancelled.</summary>
    Task<BookDesignPalette?> CustomBookPaletteAsync( TOwner owner, IReadOnlyList<string> initial, IReadOnlyCollection<string> takenNames ) =>
        ShowAsync<BookDesignPalette?>( owner, new BookPaletteDialog( initial, takenNames ) );

    /// <summary>The chosen book palette key, or null when cancelled.</summary>
    Task<string?> ChooseBookPaletteAsync( TOwner owner, IReadOnlyList<ViewChoice<string>> palettes ) =>
        ShowAsync<string?>( owner, new TextChoiceDialog( FormattingText.RibbonApplyBookColors, palettes, FormattingText.ApplyBookColors ) );

    /// <summary>Whether the previewed design import was confirmed.</summary>
    Task<bool> ImportBookDesignAsync( TOwner owner, BookDesignImport import ) =>
        ShowAsync<bool>( owner, new BookDesignImportDialog( import ) );

    Task<string?> RenameBookDesignAsync( TOwner owner, BookTheme design ) =>
        ShowAsync<string?>( owner, new RenameBookDesignDialog( design ) );

    Task<ImmutableArray<string>?> StyleExportAsync( TOwner owner, IReadOnlyList<NamedStyle> styles ) =>
        ShowAsync<ImmutableArray<string>?>( owner, new StyleExportDialog( styles ) );

    Task<ImmutableArray<StyleImportAction>?> StyleImportAsync( TOwner owner, ImmutableArray<StyleImportEntry> entries ) =>
        ShowAsync<ImmutableArray<StyleImportAction>?>( owner, new StyleImportDialog( entries ) );

    Task<StyleMergeChoice?> StyleMergeAsync( TOwner owner, StyleCatalogRequest catalog, ImmutableArray<ImmutableArray<NamedStyle>> candidates, Func<string, IReadOnlyCollection<string>, StyleMergePreview> preview ) =>
        ShowAsync<StyleMergeChoice?>( owner, new StyleMergeDialog( catalog, candidates, preview ) );

    Task<StyleReplacementChoice?> StyleReplacementAsync( TOwner owner, StyleCatalogRequest catalog, string? activePath, Func<string, string, string?, StyleReplacementPreview> preview ) =>
        ShowAsync<StyleReplacementChoice?>( owner, new StyleReplacementDialog( catalog, activePath, preview ) );

    Task<StyleFromSelectionChoice?> StyleFromSelectionAsync( TOwner owner, StyleSeed seed, string suggestedName ) =>
        ShowAsync<StyleFromSelectionChoice?>( owner, new StyleFromSelectionDialog( seed, suggestedName ) );

    Task<NamedStyle?> StyleAsync( TOwner owner, NamedStyle style, bool create, StyleEditorContext? context = null ) =>
        ShowAsync<NamedStyle?>( owner, new StyleEditorDialog( style, create, context ) );

    Task<BookTheme?> DesignDefinitionAsync( TOwner owner, BookTheme initial, bool create ) =>
        ShowAsync<BookTheme?>( owner, new DesignDefinitionDialog( initial, create ) );

    Task<BookThemeChange?> BookThemesAsync( TOwner owner, BookThemeRequest request ) =>
        ShowAsync<BookThemeChange?>( owner, new BookThemesDialog( request ) );

    Task<StyleOptimizationSettings?> StyleOptimizationOptionsAsync( TOwner owner, bool currentAvailable, bool selectionAvailable ) =>
        ShowAsync<StyleOptimizationSettings?>( owner, new StyleOptimizationOptionsDialog( currentAvailable, selectionAvailable ) );

    Task<StyleOptimizationChoice?> StyleOptimizationPreviewAsync( TOwner owner, StyleOptimizationPreview preview ) =>
        ShowAsync<StyleOptimizationChoice?>( owner, new StyleOptimizationPreviewDialog( preview ) );

    Task<ImmutableDictionary<string, string>?> ParagraphFormattingAsync( TOwner owner, ParagraphFormatRequest request ) =>
        ShowAsync<ImmutableDictionary<string, string>?>( owner, new ParagraphFormattingDialog( request ) );

    Task<ImmutableDictionary<string, string>?> StyleUpdateAsync( TOwner owner, StyleUpdatePreview preview ) =>
        ShowAsync<ImmutableDictionary<string, string>?>( owner, new StyleUpdateDialog( preview ) );
}
