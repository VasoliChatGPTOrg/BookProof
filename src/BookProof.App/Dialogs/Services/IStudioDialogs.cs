namespace Vipl.BookProof.App.Dialogs;

/// <summary>Combines the installed editors with dialogs that need services from multiple features.</summary>
internal interface IStudioDialogs :
    IAutomationDialogs<Window>,
    IDocumentSurfacesDialogs<Window>,
    IEpubStructureDialogs<Window>,
    IFindingsDialogs<Window>,
    IFormattingDialogs<Window>,
    INavigationDialogs<Window>,
    IPdfEvidenceDialogs<Window>,
    IPrintSetupDialogs<Window>,
    IReadingDialogs<Window>,
    IReviewDialogs<Window>,
    IRichContentDialogs<Window>,
    IShellDialogs<Window>,
    ISourceEditingDialogs<Window>
{
    Task<ImageDialogChoice?> ImageAsync( Window owner, ImageDialogRequest request );

    /// <summary>Reviews one text normalization of the Revision; the accepted changes of a current preview, or null when cancelled.</summary>
    Task<PreparationSelection<TextNormalizationOptions, TextNormalizationFinding>?> TextNormalizationAsync( Window owner, TextNormalizationRequest request );

    /// <summary>Reviews the opt-in OCR heuristics over the Revision; the accepted proposals of a current preview, or null when cancelled.</summary>
    Task<PreparationSelection<OcrHeuristicOptions, HeuristicProposal>?> OcrHeuristicsAsync( Window owner, OcrHeuristicsRequest request );

    /// <summary>Reviews the print output's structure settings over the Revision; the settings of a current preview, or null when cancelled.</summary>
    Task<StructureReviewOptions?> StructureDetectionAsync( Window owner, StructureDetectionRequest request );

#if BOOKPROOF_PUBLISHING
    /// <summary>Shows the publication dashboard; the identifier of the command to run next, or null.</summary>
    Task<string?> PublicationReadinessAsync( Window owner, PublicationReadiness readiness );
#endif
}
