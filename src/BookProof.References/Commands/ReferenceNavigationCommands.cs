namespace Vipl.BookProof.References;

/// <summary>
/// The loaded scan as the workspace reads it: its content identity, the name it was opened with, its text layer, the OCR of the pages
/// without one (#686) and where runs of its text stand on their pages.
/// </summary>
public sealed record ReferenceScan( string Identity, string Name, PdfTextLayer? Text, ScanOcrSource Ocr, ScanTextMeasure TextRegions );

/// <summary>
/// Writes a copy made from the revision through the same checks as Export EPUB: drafts applied, validation, protected inputs. The report
/// is read when the copy is written.
/// </summary>
public delegate Task ReferenceExportWriter( Func<Book, Task<byte[]>> copy, Func<string?> report );

/// <summary>The separate EPUB copy a reader chose for a reference export, and what holds it open until the write is over or given up.</summary>
public sealed record ReferenceExportTarget( string Name, ReferenceExportWriter WriteAsync, IDisposable? Held = null );

/// <summary>What the commands for cited and canonical places need from the workspace that shows those places.</summary>
public interface IReferenceNavigationHost<out TOwner> : IReferenceCommandHost<TOwner>
{
    /// <summary>The content identity of the loaded scan; null without one.</summary>
    string? Scan { get; }

    /// <summary>The loaded scan once its text layer has been read; null without one.</summary>
    Task<ReferenceScan?> ReadScanAsync();

    Task ShowScanPageAsync( int page );

    /// <summary>Shows a page of the scan with the place a label was read from.</summary>
    Task ShowScanEvidenceAsync( int page, ReferenceScanRegion? region );

    /// <summary>Whether the pane of a side is shown.</summary>
    bool Shows( BookSide side );

    /// <summary>Selects a range in the pane of its own side and leaves the other panes where they are.</summary>
    void SelectText( SourceBuffer buffer, int offset, int endOffset );

    /// <summary>Opens a source range in Code; false when its unchanged target is not the active one any more.</summary>
    Task<bool> RevealAsync( DocumentLocation start, int length, Func<bool> current );

    Task OpenAsync( DocumentLocation location, Func<bool> current );

    Task CopyAsync( string text );

    Task<ReferenceExportTarget?> PickExportAsync( Book book );

    void UpdateDocumentStatus();

    /// <summary>Shows the place of the caret in the status bar again.</summary>
    void UpdatePosition();
}

/// <summary>
/// The commands that lead to cited places of the revision and to canonical places of the revision, the original and the scan (#467, #607
/// to #609). A place is shown, and a result reported, only in the workspace, book and references its dialog was opened for.
/// </summary>
public sealed class ReferenceNavigationCommands<TOwner>( IReferenceNavigationHost<TOwner> host, IReferenceDialogs<TOwner> dialogs, ReferenceMarks marks )
{
    /// <summary>
    /// Shows the library's records with the places of the committed revision that cite them (#467) and opens the chosen
    /// place in Code with the cited text selected. A place is opened only while the book and library it was read from are current.
    /// </summary>
    public async Task ShowUsageAsync()
    {
        ReferenceUsageNavigation navigation = new( Open );
        Report( await navigation.ShowAsync( usage => dialogs.ReferenceUsageAsync( host.Owner, usage ),
            RevealRevisionAsync,
            ( anchor, current ) => host.OpenAsync( new( BookSide.Revision, anchor.Path, anchor.ElementId ), current ) ) );
    }

    /// <summary>
    /// Captures and verifies the revision's source coordinates against the loaded scan (#607). The dialog works on the session through its
    /// workbench, one Undo step per action, once the scan's text layer has been read; the scan is only read. The coordinate chosen to show
    /// opens its scan page and its anchored text in Code, while the book, scan and reference systems are those it was chosen from.
    /// Pages without a text layer are offered to OCR (#686). The dialog can add a label at the caret the active document has when it
    /// opens, on either side. A label whose rectangle on the scan page is recorded is shown with it; for a label read from the scan's own
    /// text layer that rectangle is measured from the same bytes when it is imported.
    /// </summary>
    public async Task ShowSourceCoordinatesAsync()
    {
        var session = host.Session;
        if ( await host.ReadScanAsync() is not { } scan || !Shown( session ) || session.Project.After is null )
            return;

        SourceCoordinateWorkbench workbench = new( session, scan.Identity, scan.Name, scan.Text, session.Project.PdfPage )
        {
            Caret = host.Selection( editable: false ) is { Buffer: var buffer } caret ? new( buffer.Side, buffer.Path, caret.Text, caret.Active ) : null,
            Ocr = scan.Ocr,
            TextRegions = scan.TextRegions
        };
        var chosen = await dialogs.SourceCoordinatesAsync( host.Owner, workbench );
        host.UpdateContentCommands();
        if ( chosen is not { } id || host.Closed )
            return;

        Report( await workbench.ShowAsync( id, Open, host.ShowScanEvidenceAsync, RevealAsync ) );
    }

    /// <summary>
    /// Finds canonical locators, copies the selected quotation with its locator and exports an EPUB copy with one scheme's markers (#608).
    /// The dialog reads the committed revision and the reference systems as they are when it opens, together with the revision text
    /// selected then; a place it chooses is shown in Code, an export it chooses is written as a separate copy, and nothing else changes.
    /// </summary>
    public async Task ShowLocatorsAsync()
    {
        var session = host.Session;
        ReferenceLocatorRequest request = new( session, Open );
        var selection = host.Selection( editable: false ) is { Buffer: { Side: BookSide.Revision } buffer } selected
            ? new ReferenceSelection( buffer.Path, selected.Text, selected.Anchor, selected.Active )
            : null;

        // #686: the workbench builds every scheme's reference map off the UI thread before the dialog opens.
        if ( await request.OpenAsync( selection, host.CopyAsync, marks.StatusVisible ) is not { } workbench )
            return;
        workbench.ShowInline = marks.InlineVisible;
        var choice = await dialogs.ReferenceLocatorsAsync( host.Owner, workbench );
        if ( !Shown( session ) )
            return;
        var notStored = marks.Choose( session.Project, workbench.ShowStatus, workbench.ShowInline );

        ReferenceExportTarget? target = null;
        try
        {
            Report( await request.ApplyAsync( choice,
                RevealRevisionAsync,
                async book => ( target = await host.PickExportAsync( book ) )?.Name,
                ( _, scheme, pageList ) => ExportAsync( target!, scheme, pageList ) ) ?? notStored );
        }
        finally
        {
            target?.Held?.Dispose();
        }
    }

    /// <summary>
    /// Writes a separate EPUB copy whose text carries the scheme's readable markers and, when asked and allowed, its page list; the
    /// revision and the project are not changed.
    /// </summary>
    public Task ExportAsync( ReferenceExportTarget target, string scheme, bool pageList )
    {
        ReferenceExportReport? report = null;
        return target.WriteAsync( async book =>
        {
            var result = await ReferenceExport.ExportAsync( book, host.Session.Project.References, scheme, pageList );
            report = result.Report;
            return result.Bytes;
        },
            () => report?.Describe( host.Session.Project.References ) );
    }

    /// <summary>
    /// Compares editions by canonical references and confirmed correspondences (#609). The dialog compares the committed revision, the
    /// read-only original and the loaded scan, and records or removes correspondences as single Undo steps; the matches it closes with are
    /// shown each in the pane of its own source.
    /// </summary>
    public async Task CompareEditionsAsync()
    {
        var session = host.Session;
        var choice = await dialogs.EditionComparisonAsync( host.Owner, new( session, host.Scan ) );
        host.UpdateContentCommands();
        if ( choice is null || host.Closed )
            return;

        EditionComparisonNavigation navigation = new( session, () => Shown( session ), host.Shows, host.SelectText, () => host.Scan, host.ShowScanPageAsync );
        var status = await navigation.ShowAsync( choice );
        if ( host.Closed )
            return;

        host.UpdateDocumentStatus();
        host.UpdatePosition();
        host.Report( status );
    }

    private Task<bool> RevealRevisionAsync( ( string Path, int Offset, int Length ) place, Func<bool> current ) => RevealAsync( BookSide.Revision, place, current );

    private Task<bool> RevealAsync( BookSide side, ( string Path, int Offset, int Length ) place, Func<bool> current ) =>
        host.RevealAsync( new( side, place.Path )
        {
            SourceOffset = place.Offset
        }, place.Length, current );

    private EditingSession? Open() => host.Closed ? null : host.Session;

    private bool Shown( EditingSession session ) => ReferenceEquals( Open(), session );

    private void Report( string? message )
    {
        if ( message is not null )
        {
            host.Report( message );
        }
    }
}
