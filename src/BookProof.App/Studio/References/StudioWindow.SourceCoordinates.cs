namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>
    /// Captures and verifies the revision's source coordinates against the loaded scan (#607). The dialog works on the session through its
    /// workbench, one Undo step per action, once the scan's text layer has been read; the scan is only read. The coordinate chosen to show
    /// opens its scan page and its anchored text in Code, while the book, scan and reference systems are those it was chosen from.
    /// Pages without a text layer are offered to OCR (#686): the scan's own bytes are rendered page by page off the UI thread, and the
    /// languages the dialog starts from are those of the revision's declared language.
    /// </summary>
    private async Task ShowSourceCoordinatesAsync()
    {
        var session = Session;
        await PdfTextTask;
        if ( _closed || !ReferenceEquals( session, Session ) || _scan.Identity is not { } scan || session.Project.After is not { } revision )
            return;

        var pdf = session.Project.PdfContent;
        SourceCoordinateWorkbench workbench = new( session, scan, session.Project.PdfName ?? PdfEvidenceText.PDFSource, ScanText.Text, session.Project.PdfPage )
        {
            Ocr = new( _runtime.ScanOcr,
                ( page, ct ) => Task.Run( () => PdfRasterizer.PageImage( pdf, page, ScanOcrFallback.PageImageDpi ), ct ),
                ScanOcrFallback.LanguagesFor( TextNormalization.BookLanguage( revision.Metadata ) ) )
        };
        var chosen = await _runtime.ReferenceDialogs.SourceCoordinatesAsync( this, workbench );
        UpdateContentCommands();
        if ( chosen is not { } id || _closed )
            return;

        var message = await workbench.ShowAsync( id,
            () => _closed ? null : Session,
            page => PdfPages.SetLivePdfPageAsync( page, false ),
            RevealReferenceRangeAsync );
        if ( message is not null )
        {
            GlobalStatus.Text = message;
        }
    }

    private Task<bool> RevealReferenceRangeAsync( ( string Path, int Offset, int Length ) place, Func<bool> current ) =>
        RevealSourceRangeAsync( new DocumentLocation( BookSide.Revision, place.Path )
        {
            SourceOffset = place.Offset
        }, place.Length, current );
}
