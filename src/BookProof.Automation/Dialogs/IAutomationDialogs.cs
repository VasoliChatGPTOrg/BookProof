namespace Vipl.BookProof.Automation;

/// <summary>Creates the Automation views and requests their typed results from the current platform.</summary>
public interface IAutomationDialogs<in TOwner> : IDialogPresenter<TOwner>
{
    // These labels follow the selected output settings and the current interface language.
    string NormalizationTitle { get; }
    OcrHeuristicsLabels OcrLabels { get; }
    StructureDetectionLabels StructureLabels { get; }

    /// <summary>Review one normalization of the Revision. Cancellation returns no selection.</summary>
    Task<PreparationSelection<TextNormalizationOptions, TextNormalizationFinding>?> TextNormalizationAsync( TOwner owner, TextNormalizationRequest request ) =>
        ShowAsync<PreparationSelection<TextNormalizationOptions, TextNormalizationFinding>?>( owner, new TextNormalizationDialog( request, NormalizationTitle ) );

    /// <summary>Review OCR proposals before applying any of them.</summary>
    Task<PreparationSelection<OcrHeuristicOptions, HeuristicProposal>?> OcrHeuristicsAsync( TOwner owner, OcrHeuristicsRequest request ) =>
        ShowAsync<PreparationSelection<OcrHeuristicOptions, HeuristicProposal>?>( owner, new OcrHeuristicsDialog( request, OcrLabels ) );

    Task<StructureReviewOptions?> StructureDetectionAsync( TOwner owner, StructureDetectionRequest request ) =>
        ShowAsync<StructureReviewOptions?>( owner, new StructureDetectionDialog( request, StructureLabels ) );

    /// <summary>The edited text transform rules and the accepted changes of their current dry run, or null when cancelled.</summary>
    Task<TransformRulesChoice?> TransformRulesAsync( TOwner owner, TransformRulesRequest request ) =>
        ShowAsync<TransformRulesChoice?>( owner, new TransformRulesDialog( request ) );

    /// <summary>Edits the ordered CSS transform rules and reviews their dry run; null when cancelled.</summary>
    Task<CssRulesChoice?> CssRulesAsync( TOwner owner, CssRulesRequest request ) =>
        ShowAsync<CssRulesChoice?>( owner, new CssRulesDialog( request ) );

    /// <summary>Edits the ordered HTML transform rules and reviews their dry run; null when cancelled.</summary>
    Task<HtmlRulesChoice?> HtmlRulesAsync( TOwner owner, HtmlRulesRequest request ) =>
        ShowAsync<HtmlRulesChoice?>( owner, new HtmlRulesDialog( request ) );

    Task<HtmlMovePreview?> MoveElementsAsync( TOwner owner, MoveElementsRequest request ) =>
        ShowAsync<HtmlMovePreview?>( owner, new MoveElementsDialog( request ) );
}
