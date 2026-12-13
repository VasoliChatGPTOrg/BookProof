namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string SourceCoordinatesCommand = "source-coordinates";

    private void RegisterSourceCoordinatesCommand() => _commandRouter.Register( SourceCoordinatesCommand, ShowSourceCoordinatesAsync, () => RevisionUnavailable() ?? PdfUnavailable() );

    /// <summary>
    /// Captures and verifies the revision's source coordinates against the loaded scan (#607). The dialog works on the session through its
    /// workbench, one Undo step per action, once the scan's text layer has been read; the scan is only read. The coordinate chosen to show
    /// opens its scan page and its anchored text in Code, while the book, scan and reference systems are those it was chosen from.
    /// </summary>
    private async Task ShowSourceCoordinatesAsync()
    {
        var session = Session;
        await PdfTextTask;
        if ( _closed || !ReferenceEquals( session, Session ) || _scan.Identity is not { } scan || session.Project.After is null )
            return;

        SourceCoordinateWorkbench workbench = new( session, scan, session.Project.PdfName ?? UiText.PDFSource, _pdfText, session.Project.PdfPage );
        var chosen = await _runtime.ReferenceDialogs.SourceCoordinatesAsync( this, workbench );
        UpdateContentCommands();
        if ( chosen is not { } id || _closed )
            return;

        var message = await workbench.ShowAsync( id,
            () => _closed ? null : Session,
            page => SetLivePdfPageAsync( page, false ),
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
