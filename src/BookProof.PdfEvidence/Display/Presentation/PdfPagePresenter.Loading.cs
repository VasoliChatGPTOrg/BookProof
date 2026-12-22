namespace Vipl.BookProof.PdfEvidence;

/// <summary>Installs, clears and retires the scan of the workspace and makes it the source the reader works in.</summary>
public sealed partial class PdfPagePresenter
{
    /// <summary>Installs a chosen scan. Its page mapping and its view start over.</summary>
    public Task OpenAsync( ImmutableArray<byte> pdf, string name, string? path = null, PdfSourceInfo? prepared = null, bool markDirty = true ) =>
        LoadAsync( pdf, name, path, prepared, restored: false, markDirty );

    /// <summary>Shows the scan the session already holds, with the page mapping and the view it was left with.</summary>
    public Task RestoreAsync( string? path = null, PdfSourceInfo? prepared = null ) =>
        LoadAsync( Session.Project.PdfContent, Session.Project.PdfName ?? "source.pdf", path, prepared, restored: true, markDirty: false );

    private async Task LoadAsync( ImmutableArray<byte> pdf, string name, string? path, PdfSourceInfo? prepared, bool restored, bool markDirty )
    {
        if ( host.Writing )
        {
            throw new BookOperationRefusedException( PdfEvidenceText.WaitForTheFileWriteBeforeReplacingTheSource );
        }

        prepared ??= await scans.PrepareAsync( pdf, CancellationToken.None );
        if ( _retired )
            return;
        var replaced = !restored && !Session.Project.PdfContent.IsDefault;
        if ( !restored )
        {
            host.CaptureReading();
        }

        _pdfDisplayOperation.Cancel();
        Renderer.Bind( pdf );
        Scan.Bind( prepared, path );
        if ( !restored )
        {
            State.PdfView = new();
        }

        Session.ReplacePdf( pdf, name, Scan.PageCount, restored, markDirty );
        // The read keeps its text layer only for the scan the session holds, and a short read can finish before its
        // continuation is awaited, so it starts once the session holds these bytes.
        TextLayer.ReadPdfText( pdf );
        using ( _restoring.Enter() )
        {
            await RenderLivePdfAsync();
            if ( !_retired && pdf == Session.Project.PdfContent )
            {
                await host.RefreshAfterDraftEditAsync();
            }
        }

        if ( replaced )
        {
            host.ShowStatus( PdfEvidenceText.PDFReplacedCalibrationResetForTheNewScan );
        }
    }

    /// <summary>The reader works in the scan: a synchronization that still moves it stops, and the window shows it as the active source.</summary>
    public void ActivatePdfSource()
    {
        if ( Continuous is { } continuous )
        {
            host.Scroll.Stop( continuous.Viewport );
        }

        if ( !State.PdfFocused )
        {
            host.CancelSynchronization();
        }

        State.PdfFocused = true;
        host.ScanActivated();
    }

    /// <summary>Forgets the scan that is being removed or replaced, with its rendered pages and its text.</summary>
    public void Clear()
    {
        Scan.Clear();
        TextLayer.ForgetPdfText();
        ReleaseDisplay();
        Renderer.Bind( default );
        UpdatePdfInspector();
    }

    /// <summary>
    /// Ends the display as its window closes. A successor window renders the same scan through the shared page cache and
    /// releases it when it closes.
    /// </summary>
    public void Retire( bool succeeded )
    {
        _retired = true;
        ReleaseDisplay();
        if ( !succeeded )
        {
            Renderer.Dispose();
        }
    }

    private void ReleaseDisplay()
    {
        _pdfDisplayOperation.Cancel();
        DisplayedImage?.Source = null;
        Inspector.Image.Source = null;
        Scan.ReleaseRaster();
    }
}
