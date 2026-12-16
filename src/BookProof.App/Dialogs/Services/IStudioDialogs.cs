namespace Vipl.BookProof.App.Dialogs;

/// <summary>The Full edition's installed dialog contracts. Each module owns its views and typed results.</summary>
internal interface IStudioDialogs :
    IAutomationDialogs<Window>,
    IDocumentSurfacesDialogs<Window>,
    IEpubStructureDialogs<Window>,
    IFindingsDialogs<Window>,
    IFormattingDialogs<Window>,
    INavigationDialogs<Window>,
    IPdfEvidenceDialogs<Window>,
    IPrintSetupDialogs<Window>,
#if BOOKPROOF_PUBLISHING
    IPublishingDialogs<Window>,
#endif
    IReadingDialogs<Window>,
    IReviewDialogs<Window>,
    IRichContentDialogs<Window>,
    IShellDialogs<Window>,
    ISourceEditingDialogs<Window>
{
}
