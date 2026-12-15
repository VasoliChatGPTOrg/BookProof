namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>The loaded scan's text layer once it has been read, used to align its pages with the books by their words.</summary>
    private PdfTextLayer? _pdfText;

    // Session: reset by ForgetPdfText.
    private readonly LatestOperation _pdfTextWork = new();

    /// <summary>The read of the loaded scan's text layer that a new or cleared scan replaces.</summary>
    internal Task PdfTextTask { get; private set; } = Task.CompletedTask;

    /// <summary>Starts reading the text layer of a newly bound scan in the background; synchronization uses it once it is read.</summary>
    private void ReadPdfText( ImmutableArray<byte> pdf )
    {
        _pdfText = null;
        PdfTextTask = ReadPdfTextAsync( pdf, _pdfTextWork.Begin() );
    }

    private void ForgetPdfText()
    {
        _pdfTextWork.Cancel();
        _pdfText = null;
        PdfTextTask = Task.CompletedTask;
    }

    private async Task ReadPdfTextAsync( ImmutableArray<byte> pdf, LatestOperation.Ticket operation )
    {
        using var lifetime = operation;
        try
        {
            var text = await Task.Run( () => PdfTextReader.Read( pdf, operation.Token ), operation.Token );
            if ( !operation.IsCurrent || _closed || pdf != Session.Project.PdfContent )
                return;
            _pdfText = text;
            // The next synchronization maps the scan's pages to the books by their text.
            RetireNavigationMap();
            QueuePositionStatus();
        }
        catch ( OperationCanceledException )
        {
        }
        catch ( Exception ex )
        {
            if ( OperationFailure( ex, PdfEvidenceText.PDFSource, UiText.PdfTextUnreadable ) is { } failure && operation.IsCurrent )
            {
                GlobalStatus.Text = failure;
            }
        }
    }
}
