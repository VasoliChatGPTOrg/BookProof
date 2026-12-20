namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>
    /// Captures and verifies the revision's source coordinates against the loaded scan (#607). The dialog works on the session through its
    /// workbench, one Undo step per action, once the scan's text layer has been read; the scan is only read. The coordinate chosen to show
    /// opens its scan page and its anchored text in Code, while the book, scan and reference systems are those it was chosen from.
    /// Pages without a text layer are offered to OCR (#686): the scan's own bytes are rendered page by page off the UI thread, and the
    /// languages the dialog starts from are those of the revision's declared language. The dialog can add a label at the caret the
    /// active document has when it opens, on either side. A label whose rectangle on the scan page is recorded is shown with it; for a
    /// label read from the scan's own text layer that rectangle is measured from the same bytes when it is imported.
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
            Caret = ReferenceCaretPlace(),
            Ocr = new( _runtime.ScanOcr,
                ( page, ct ) => Task.Run( () => PdfRasterizer.PageImage( pdf, page, ScanOcrFallback.PageImageDpi ), ct ),
                ScanOcrFallback.LanguagesFor( TextNormalization.BookLanguage( revision.Metadata ) ) ),
            TextRegions = ( runs, ct ) => Task.Run( () => ScanTextRegions( pdf, runs, ct ), ct )
        };
        var chosen = await _runtime.ReferenceDialogs.SourceCoordinatesAsync( this, workbench );
        UpdateContentCommands();
        if ( chosen is not { } id || _closed )
            return;

        var message = await workbench.ShowAsync( id,
            () => _closed ? null : Session,
            ( page, region ) => PdfPages.ShowLabelEvidenceAsync( page, region is null ? null : new Rect( region.Left, region.Top, region.Width, region.Height ) ),
            RevealReferenceRangeAsync );
        if ( message is not null )
        {
            GlobalStatus.Text = message;
        }
    }

    /// <summary>The rectangles PDFium measures for runs of the scan's text layer, as the scan regions a label's provenance records.</summary>
    private static ImmutableArray<ReferenceScanRegion?> ScanTextRegions( ImmutableArray<byte> pdf, ImmutableArray<( int Page, int Start, string Text )> runs, CancellationToken ct ) =>
    [
        .. PdfTextReader.Rectangles( pdf, runs, ct )
            .Select( rectangle => rectangle is { } measured ? new ReferenceScanRegion( measured.X, measured.Y, measured.Width, measured.Height ) : null )
    ];

    /// <summary>The caret of the active document as its editor shows it, in Code or Design; null when no document text has one.</summary>
    private ReferenceCaret? ReferenceCaretPlace()
    {
        if ( ActiveBuffer is not { } buffer || ContentSelectionUnavailable() is not null )
            return null;

        var input = Selections.Peek();
        return new( buffer.Side, buffer.Path, input.Source.Text, input.Range.Active );
    }

    private Task<bool> RevealReferenceRangeAsync( ( string Path, int Offset, int Length ) place, Func<bool> current ) =>
        RevealReferenceRangeAsync( BookSide.Revision, place, current );

    private Task<bool> RevealReferenceRangeAsync( BookSide side, ( string Path, int Offset, int Length ) place, Func<bool> current ) =>
        RevealSourceRangeAsync( new DocumentLocation( side, place.Path )
        {
            SourceOffset = place.Offset
        }, place.Length, current );
}
