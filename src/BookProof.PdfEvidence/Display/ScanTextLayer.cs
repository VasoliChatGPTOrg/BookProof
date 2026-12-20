namespace Vipl.BookProof.PdfEvidence;

/// <summary>Publishes a completed text layer only while its scan is still bound to the session.</summary>
public sealed class ScanTextLayer( Func<ImmutableArray<byte>, bool> current,
    Action published,
    Action<Exception, string> report,
    Func<ImmutableArray<byte>, CancellationToken, Task<PdfTextLayer>>? read = null ) : IDisposable
{
    /// <summary>The loaded scan's text layer once it has been read, used to align its pages with the books by their words.</summary>
    public PdfTextLayer? Text { get; private set; }

    // Session: reset by ForgetPdfText.
    private readonly LatestOperation _pdfTextWork = new();

    /// <summary>The read of the loaded scan's text layer that a new or cleared scan replaces.</summary>
    public Task Pending { get; private set; } = Task.CompletedTask;

    /// <summary>Starts reading the text layer of a newly bound scan in the background; synchronization uses it once it is read.</summary>
    public void ReadPdfText( ImmutableArray<byte> pdf )
    {
        Text = null;
        Pending = ReadPdfTextAsync( pdf, _pdfTextWork.Begin() );
    }

    public void ForgetPdfText()
    {
        _pdfTextWork.Cancel();
        Text = null;
        Pending = Task.CompletedTask;
    }

    private async Task ReadPdfTextAsync( ImmutableArray<byte> pdf, LatestOperation.Ticket operation )
    {
        using var lifetime = operation;
        try
        {
            var text = read is null
                ? await Task.Run( () => PdfTextReader.Read( pdf, operation.Token ), operation.Token )
                : await read( pdf, operation.Token );
            if ( !operation.IsCurrent || !current( pdf ) )
                return;
            Text = text;
            // The next synchronization maps the scan's pages to the books by their text.
            published();
        }
        catch ( OperationCanceledException )
        {
        }
        catch ( Exception ex )
        {
            if ( operation.IsCurrent )
            {
                report( ex, PdfEvidenceText.PdfTextUnreadable );
            }
        }
    }

    public void Dispose() => _pdfTextWork.Dispose();
}
