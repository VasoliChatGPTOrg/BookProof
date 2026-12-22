namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private ScanTextLayer ScanText => field ??= _owned.Add( new ScanTextLayer(
        pdf => !_closed && pdf == Session.Project.PdfContent,
        () =>
        {
            RetireNavigationMap();
            PositionIndicator.Queue();
        },
        ( exception, message ) => ShowOperationFailure( exception, PdfEvidenceText.PDFSource, message ) ) );

    internal Task PdfTextTask => ScanText.Pending;
}
