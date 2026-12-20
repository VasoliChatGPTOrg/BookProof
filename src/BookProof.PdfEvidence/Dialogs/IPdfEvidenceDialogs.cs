namespace Vipl.BookProof.PdfEvidence;

/// <summary>Creates the PdfEvidence views and requests their typed results from the current platform.</summary>
public interface IPdfEvidenceDialogs<in TOwner> : IDialogPresenter<TOwner>
{
    Task<PdfReferenceRegion?> PdfRegionAsync( TOwner owner, PdfReferenceRegion current, int pages ) =>
        ShowAsync<PdfReferenceRegion?>( owner, new PdfRegionDialog( current, pages ) );
}
