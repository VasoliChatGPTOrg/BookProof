using Vipl.BookProof.References.Localization;

namespace Vipl.BookProof.References;

/// <summary>A coordinate of the chosen scheme as the dialog lists it, with the state the revision gives it.</summary>
public sealed record SourceCoordinateRow( ReferenceCoordinateState State, string Text )
{
    public override string ToString() => Text;
}

/// <summary>
/// What OCR needs to read a scan's pages that have no text layer (#686): the engine, a renderer of one PDF page as a PNG image (null when
/// the page cannot be rendered) and the Tesseract languages of the scan, such as <c>deu+lat</c>.
/// </summary>
public sealed record ScanOcrSource( IScanOcr Engine, Func<int, CancellationToken, Task<ImmutableArray<byte>?>> PageImage, string Languages );

/// <summary>
/// The place of the editor caret when the dialog opened (#686): the side and document it is in, that document's source as the editor
/// shows it, and the caret's offset in it.
/// </summary>
public sealed record ReferenceCaret( BookSide Side, string Path, string Source, int Offset );

/// <summary>
/// The capture and verification operations of the source coordinates dialog (#607) on one session and one loaded scan. Every change is
/// one <see cref="ReferenceProject.ChangeReferences"/> transaction against the library it was prepared from, so it is one Undo step and a
/// stale library is refused; the scan bytes and its text layer are only read. Each operation answers with the status to show.
/// </summary>
public sealed class SourceCoordinateWorkbench( EditingSession session, string scan, string scanName, PdfTextLayer? text, int pdfPage )
{
    private readonly Book? _revision = session.Project.After;
    private readonly Book? _original = session.Project.Before;
    private readonly ImmutableArray<byte> _pdf = session.Project.PdfContent;

    /// <summary>
    /// The OCR fallback for pages without a text layer (#686), or null for none: then an image-only scan is refused as before. A page
    /// that already has text keeps it.
    /// </summary>
    public ScanOcrSource? Ocr { get; init; }

    /// <summary>
    /// Where runs of the scan's own text stand on their pages (#686), or null when the scan's reader cannot tell: then a label read
    /// from a text layer is imported without the rectangle of its evidence, as before.
    /// </summary>
    public ScanTextMeasure? TextRegions { get; init; }

    /// <summary>The editor caret a label can be added at (#686), or null when no document's text had the caret.</summary>
    public ReferenceCaret? Caret { get; init; }

    /// <summary>The sides whose text is loaded, the revision first: the page markers each already carries can be captured.</summary>
    public ImmutableArray<BookSide> TextSides => [ .. new[] { BookSide.Revision, BookSide.Original }.Where( side => BookOf( side ) is not null ) ];

    /// <summary>Whether Import reads pages of this scan by OCR (#686): the engine can run and at least one page has no text of its own.</summary>
    public bool ReadsByOcr => text is not null && Ocr is { Engine.IsAvailable: true } && text.Pages.Any( string.IsNullOrWhiteSpace );

    /// <summary>The Tesseract languages offered for those pages, which the reader may change before importing.</summary>
    public string OcrLanguages => Ocr?.Languages ?? "";

    /// <summary>
    /// A page change can notify other editors and replace the chosen marker before text is revealed.
    /// Each asynchronous step must still belong to the same view, books, scan and reference library. The anchored text is revealed on
    /// the coordinate's own side: a label of the original (#686) is shown in the original, never looked up in the revision. The scan
    /// page is shown with the rectangle where the label was read on it, when its provenance records one (#686).
    /// </summary>
    public async Task<string?> ShowAsync( Guid id,
        Func<EditingSession?> currentSession,
        Func<int, ReferenceScanRegion?, Task> showPage,
        Func<BookSide, ( string Path, int Offset, int Length ), Func<bool>, Task<bool>> showText )
    {
        var library = Library;
        var page = session.Project.PdfPage;
        if ( !Current() || _revision is null || library.Coordinates.FirstOrDefault( entry => entry.Id == id ) is not { } coordinate )
            return Stale();

        if ( coordinate.Provenance is { PdfPage: { } target } provenance && provenance.ScanOf( scan ) == ReferenceEvidenceScan.Current )
        {
            page = target;
            await showPage( target, provenance.Region );
            if ( !Current() )
                return Stale();
        }

        if ( coordinate.Anchor is not { } anchor )
            return Shown();
        if ( ( coordinate.Side == BookSide.Original ? _original : _revision ) is not { } book )
            return Stale();

        var place = await Task.Run( () => CitationAnchors.SourceRange( book, anchor ) );
        if ( !Current() || place is { } range && !await showText( coordinate.Side, range, Current ) )
            return Stale();
        return Current() ? Shown() : Stale();

        string Shown() => ReferenceUiText.Format( ReferenceUiText.SourceCoordinatesShown, Format( coordinate.Scheme, coordinate.Label ), page );

        bool Current() => ReferenceEquals( currentSession(), session ) && ReferenceEquals( session.Project.After, _revision ) &&
            ReferenceEquals( session.Project.Before, _original ) && session.Project.PdfContent == _pdf && ReferenceEquals( Library, library ) && session.Project.PdfPage == page;

        string? Stale() => ReferenceEquals( currentSession(), session ) ? ReferenceUiText.SourceCoordinatesContextChanged : null;
    }

    public int PdfPage => pdfPage;

    public string ScanName => scanName;

    public ImmutableArray<ReferenceScheme> Schemes => session.Project.References.Schemes;

    private ReferenceSystemLibrary Library => session.Project.References;

    /// <summary>
    /// The coordinates of a scheme described for the list: those of the revision in library order, then those of the original when its
    /// text is loaded (#686), each placed in the text of its own side.
    /// </summary>
    public ImmutableArray<SourceCoordinateRow> Rows( string scheme )
    {
        if ( Library.FindScheme( scheme ) is not { } definition || session.Project.After is null )
            return [];

        return [ .. TextSides
            .SelectMany( side => Library.Resolve( BookOf( side )!, side ) )
            .Where( state => state.Coordinate.Scheme == scheme )
            .Select( state => new SourceCoordinateRow( state, Describe( definition, state ) ) ) ];
    }

    public string Summary( string scheme )
    {
        var rows = Rows( scheme );
        return ReferenceUiText.Format( ReferenceUiText.SourceCoordinatesSummary,
            rows.Length,
            Count( ReferenceCertainty.Observed ),
            Count( ReferenceCertainty.Inferred ),
            Count( ReferenceCertainty.Verified ),
            rows.Count( row => row.State.Coordinate.Provenance is null ),
            rows.Count( row => row.State.Uncertain ),
            rows.Count( row => row.State.Status == ReferenceCoordinateStatus.Unplaced ) );

        int Count( ReferenceCertainty certainty ) => rows.Count( row => row.State.Coordinate.Provenance?.Certainty == certainty );
    }

    /// <summary>Defines a scheme for this scan's edition; the new scheme's ID, or null with the refusal.</summary>
    public ( string Status, string? Scheme ) Define( string name, string prefix )
    {
        try
        {
            var current = Library;
            var ( defined, id ) = ReferenceCapture.DefineScanScheme( current, name, prefix, session.Project.After?.Title ?? scanName, scanName );
            session.ChangeReferences( current, defined );
            return ( ReferenceUiText.Format( ReferenceUiText.SourceCoordinatesDefined, name.Trim() ), id );
        }
        catch ( Exception error ) when ( error is BookOperationRefusedException or InvalidDataException )
        {
            return ( error.Message, null );
        }
    }

    /// <summary>
    /// Reads the scheme's markers from the text layer and places them off the UI thread, then commits them as one step against the library
    /// they were prepared from. Pages without a text layer are read by OCR in <paramref name="ocrLanguages"/> (Tesseract codes; null for
    /// <see cref="OcrLanguages"/>): a list that is not Tesseract codes, or one that names a language the engine has no trained data for,
    /// refuses the import, and without languages those pages stay unread and the status says so. Each marker is imported with the
    /// rectangle of its evidence on the scan page where that is known: from OCR's word boxes, or from <see cref="TextRegions"/> on a
    /// page with text of its own.
    /// </summary>
    public async Task<string> ImportAsync( string scheme, string? ocrLanguages = null, CancellationToken ct = default )
    {
        if ( Library.FindScheme( scheme ) is not { } definition || session.Project.After is not { } revision )
            return ReferencesErrors.ReferenceSchemeNotFound;
        if ( ScanMarkerReader.ModeOf( definition ) == ScanMarkerMode.Unsupported )
            return ReferenceUiText.SourceCoordinatesUnsupported;

        var languages = ( ocrLanguages ?? OcrLanguages ).Trim();
        if ( await OcrLanguageRefusalAsync( languages, ct ) is { } refusal )
            return refusal;

        var ( layer, recognized, ocrStatus ) = await TextLayerAsync( languages, ct );
        if ( layer is not { HasText: true } )
            return string.Join( " ", new[] { ReferenceUiText.SourceCoordinatesNoText, ocrStatus }.Where( part => part.Length > 0 ) );

        var current = Library;
        var source = ReferenceCapture.SourceTitled( current, scanName ) ?? definition.Source;
        var markers = await MarkersAsync( layer, recognized, definition, ct );
        var result = await Task.Run( () => ReferenceCapture.Import( current, revision, markers, scan, source, ct ), ct );
        return Commit( current,
            result.Library,
            () => ReferenceUiText.Format( ReferenceUiText.SourceCoordinatesImported,
                scanName,
                result.Count( ScanMarkerOutcome.Added ),
                result.Count( ScanMarkerOutcome.AlreadyCaptured ),
                result.Count( ScanMarkerOutcome.Confirmed ),
                result.Count( ScanMarkerOutcome.Conflict ),
                result.Markers.Count( marker => marker.Outcome == ScanMarkerOutcome.Added && marker.Placement != ScanMarkerPlacementStatus.Placed ) )
                + ( ocrStatus.Length > 0 ? " " + ocrStatus : "" ) );
    }

    /// <summary>
    /// The scheme's markers in the text read, each with the rectangle of its evidence where it is known: from the word boxes of a page
    /// OCR read, or from <see cref="TextRegions"/> on a page with text of its own.
    /// </summary>
    private async Task<ImmutableArray<ScanMarker>> MarkersAsync( PdfTextLayer layer, ImmutableArray<OcrPage?> recognized, ReferenceScheme scheme, CancellationToken ct )
    {
        var markers = await Task.Run( () => ScanMarkerRegions.Locate( ScanMarkerReader.Read( layer, scheme, ct ).Markers, recognized ), ct );
        return text is null || TextRegions is null ? markers : await ScanMarkerRegions.LocateInTextAsync( markers, text, TextRegions, ct );
    }

    /// <summary>
    /// Why OCR cannot read in <paramref name="languages"/>, or null when it can or has no page to read: the list is not Tesseract codes,
    /// or the engine states that it has no trained data for some of them, which are named.
    /// </summary>
    private async Task<string?> OcrLanguageRefusalAsync( string languages, CancellationToken ct )
    {
        if ( Ocr is null || !ReadsByOcr || languages.Length == 0 )
            return null;
        if ( !ScanOcrFallback.IsLanguageList( languages ) )
            return ReferenceUiText.Format( ReferenceUiText.SourceCoordinatesOcrLanguagesUnreadable, languages );

        return await Ocr.Engine.InstalledLanguagesAsync( ct ) is { } installed && ScanOcrFallback.MissingLanguages( languages, installed ) is { IsEmpty: false } missing
            ? ReferenceUiText.Format( ReferenceUiText.SourceCoordinatesOcrLanguagesMissing, string.Join( ", ", missing ) )
            : null;
    }

    /// <summary>
    /// The text layer to read markers from, with pages that have none read by <see cref="Ocr"/> in <paramref name="languages"/> where it
    /// is given and available, the pages OCR read with their word boxes (none where it read nothing) and the status of that reading
    /// (empty when there was nothing for OCR to read).
    /// </summary>
    private async Task<( PdfTextLayer? Layer, ImmutableArray<OcrPage?> Recognized, string Status )> TextLayerAsync( string languages, CancellationToken ct )
    {
        if ( text is null || Ocr is null || !ReadsByOcr )
            return ( text, [], text is not { HasText: true } && Ocr is { Engine.IsAvailable: false } ? ReferenceUiText.SourceCoordinatesOcrUnavailable : "" );
        if ( languages.Length == 0 )
            return ( text, [], ReferenceUiText.SourceCoordinatesOcrNoLanguages );

        var read = await ScanOcrFallback.CompleteAsync( text, Ocr.PageImage, Ocr.Engine, languages, ct );
        return ( read.Layer, read.Recognized,
            ReferenceUiText.Format( ReferenceUiText.SourceCoordinatesOcrPages, read.Recognized.Count( page => page is not null ), read.Unreadable.Length ) );
    }

    public string Verify( ReferenceCoordinate coordinate ) => Commit( Library, library => ReferenceCapture.Verify( library, coordinate.Id ),
        () => ReferenceUiText.Format( ReferenceUiText.SourceCoordinatesVerifiedStatus, Format( coordinate.Scheme, coordinate.Label ) ) );

    public string Correct( ReferenceCoordinate coordinate, string written ) => Library.FindScheme( coordinate.Scheme )?.Parse( written.Trim() ) is { } label
        ? Commit( Library, library => ReferenceCapture.Correct( library, coordinate.Id, label ),
            () => ReferenceUiText.Format( ReferenceUiText.SourceCoordinatesCorrected, Format( coordinate.Scheme, label ) ) )
        : ReferenceUiText.Format( ReferenceUiText.SourceCoordinatesLabelUnreadable, written.Trim() );

    /// <summary>Adds a verified label on the scan page shown, without a place in the text; Import or a later placement locates it.</summary>
    public string Assign( string scheme, string written ) => Assign( scheme, written, BookSide.Revision, null,
        label => ReferenceUiText.Format( ReferenceUiText.SourceCoordinatesAssigned, Format( scheme, label ), pdfPage ) );

    /// <summary>Adds a verified label at <see cref="Caret"/> on the scan page shown, or says that no text had the caret.</summary>
    public string AssignAtCaret( string scheme, string written ) => Caret is null
        ? ReferenceUiText.SourceCoordinatesNoCaret
        : AssignAtCaret( scheme, written, Caret.Side, Caret.Path, Caret.Source, Caret.Offset );

    /// <summary>
    /// Adds a verified label at the editor caret on the scan page shown (#686), anchored by the words after the caret in the innermost
    /// element with an ID; <paramref name="side"/> is the revision or the read-only original, whose bytes stay as they are.
    /// </summary>
    public string AssignAtCaret( string scheme, string written, BookSide side, string path, string source, int caret )
    {
        if ( BookOf( side ) is not { } book )
            return ReferenceUiText.SourceCoordinatesNoSideText;

        ReferenceCaretPlacement placement;
        try
        {
            placement = ReferenceCaretAnchors.At( book, path, source, caret );
        }
        catch ( BookOperationRefusedException error )
        {
            return error.Message;
        }

        return placement.Anchor is { } anchor
            ? Assign( scheme, written, side, anchor,
                label => ReferenceUiText.Format( ReferenceUiText.SourceCoordinatesAssignedAtCaret, Format( scheme, label ), anchor.Text, pdfPage ) )
            : Refusal( placement.Status );
    }

    /// <summary>Adds the written label as a verified coordinate on the scan page shown, at the anchor when there is one, as one step.</summary>
    private string Assign( string scheme, string written, BookSide side, CitationAnchor? anchor, Func<ReferenceLabel, string> done )
    {
        if ( Library.FindScheme( scheme )?.Parse( written.Trim() ) is not { } label )
            return ReferenceUiText.Format( ReferenceUiText.SourceCoordinatesLabelUnreadable, written.Trim() );

        var edition = ReferenceCapture.SourceTitled( Library, scanName );
        return Commit( Library,
            library => ReferenceCapture.Assign( library, scheme, label, anchor, scan, pdfPage, edition, side ).Library,
            () => done( label ) );
    }

    /// <summary>
    /// Captures the scheme's labels from the markers the text on <paramref name="side"/> already carries (#686): its page-break markers
    /// and page list, and the reference markers an export wrote. Runs off the UI thread and commits them as one step against the
    /// library they were prepared from.
    /// </summary>
    public async Task<string> ImportPageMarkersAsync( string scheme, BookSide side, CancellationToken ct = default )
    {
        if ( Library.FindScheme( scheme ) is null )
            return ReferencesErrors.ReferenceSchemeNotFound;
        if ( BookOf( side ) is not { } book )
            return ReferenceUiText.SourceCoordinatesNoSideText;

        var current = Library;
        var result = await Task.Run( () => ReferenceBookMarkers.Capture( current, book, side, scheme, ct ), ct );
        return Commit( current, result.Library, () => Imported( result ) );
    }

    /// <summary>The counts of a capture from a book's markers; a lost range end and markers of other schemes are named only when there are any.</summary>
    private static string Imported( BookMarkerCaptureResult result )
    {
        List<string> parts = [ ReferenceUiText.Format( ReferenceUiText.SourceCoordinatesPageMarkersImported,
            result.Count( ScanMarkerOutcome.Added ),
            result.Count( ScanMarkerOutcome.AlreadyCaptured ),
            result.Count( ScanMarkerOutcome.Confirmed ),
            result.Count( ScanMarkerOutcome.Conflict ),
            result.Unplaced,
            result.Unreadable.Length + result.UnreadableReferences.Length ) ];
        if ( result.EndsLost > 0 )
        {
            parts.Add( ReferenceUiText.Format( ReferenceUiText.SourceCoordinatesRangeEndsNotPlaced, result.EndsLost ) );
        }

        if ( result.OtherSchemes.IsEmpty )
            return string.Join( " ", parts );

        var schemes = result.OtherSchemes
            .Select( marker => marker.Scheme )
            .Distinct( StringComparer.Ordinal );
        parts.Add( ReferenceUiText.Format( ReferenceUiText.SourceCoordinatesOtherSchemeMarkers, result.OtherSchemes.Length, string.Join( ", ", schemes ) ) );
        return string.Join( " ", parts );
    }

    private Book? BookOf( BookSide side ) => side == BookSide.Original ? session.Project.Before : session.Project.After;

    private static string Refusal( ReferenceCaretStatus status ) => status switch
    {
        ReferenceCaretStatus.NoText => ReferenceUiText.SourceCoordinatesCaretNoText,
        ReferenceCaretStatus.NoElementId => ReferenceUiText.SourceCoordinatesCaretNoElementId,
        ReferenceCaretStatus.Ambiguous => ReferenceUiText.SourceCoordinatesCaretAmbiguous,
        _ => ReferenceUiText.SourceCoordinatesCaretInsideMarkup
    };

    public string Format( string scheme, ReferenceLabel label ) => Library.FindScheme( scheme )?.Format( label ) ?? string.Join( " ", label.Values );

    private string Commit( ReferenceSystemLibrary current, Func<ReferenceSystemLibrary, ReferenceSystemLibrary> change, Func<string> done )
    {
        try
        {
            return Commit( current, change( current ), done );
        }
        catch ( BookOperationRefusedException error )
        {
            return error.Message;
        }
    }

    private string Commit( ReferenceSystemLibrary current, ReferenceSystemLibrary updated, Func<string> done )
    {
        try
        {
            session.ChangeReferences( current, updated );
            return done();
        }
        catch ( Exception error ) when ( error is BookOperationRefusedException or InvalidDataException )
        {
            return error.Message;
        }
    }

    /// <summary>
    /// The label with its other readings, its certainty, the original when it is a label of that side, the scan page and printed page
    /// it was read on, whether its rectangle on that page is recorded, the exact text read when that differs, and its place in the text.
    /// </summary>
    private string Describe( ReferenceScheme scheme, ReferenceCoordinateState state )
    {
        var coordinate = state.Coordinate;
        var provenance = coordinate.Provenance;
        List<string> parts = [ scheme.Format( coordinate.Label ), Certainty( provenance ) ];
        if ( coordinate.Side == BookSide.Original )
        {
            parts.Add( ReferenceUiText.SourceCoordinatesOriginalSide );
        }
        if ( state.Uncertain )
        {
            parts.Add( ReferenceUiText.Format( ReferenceUiText.SourceCoordinatesAlso, string.Join( ", ", coordinate.Alternatives.Select( scheme.Format ) ) ) );
        }
        if ( state.Duplicate )
        {
            parts.Add( ReferenceUiText.SourceCoordinatesDuplicate );
        }

        parts.Add( provenance?.PdfPage is { } page ? ReferenceUiText.Format( ReferenceUiText.SourceCoordinatesPdfPage, page ) : ReferenceUiText.SourceCoordinatesNoScanPage );
        if ( provenance?.Region is not null )
        {
            parts.Add( ReferenceUiText.SourceCoordinatesRegion );
        }
        if ( provenance?.PdfPage is not null )
        {
            parts.Add( provenance.PrintedPage is { } printed ? ReferenceUiText.Format( ReferenceUiText.SourceCoordinatesPrinted, printed ) : ReferenceUiText.SourceCoordinatesNoPrinted );
        }
        if ( provenance?.ScanOf( scan ) == ReferenceEvidenceScan.OtherScan )
        {
            parts.Add( ReferenceUiText.SourceCoordinatesOtherScan );
        }
        if ( provenance is { Evidence: { } evidence } && provenance.Misread( scheme, coordinate.Label ) )
        {
            parts.Add( ReferenceUiText.Format( ReferenceUiText.SourceCoordinatesReadAs, evidence ) );
        }

        parts.Add( state.Status switch
        {
            ReferenceCoordinateStatus.Resolved => ReferenceUiText.Format( ReferenceUiText.SourceCoordinatesPlaced, coordinate.Anchor!.Path, coordinate.Anchor.Text ),
            ReferenceCoordinateStatus.Unplaced => ReferenceUiText.SourceCoordinatesUnplaced,
            _ => ReferenceUiText.SourceCoordinatesLost
        } );
        return string.Join( " · ", parts );
    }

    private static string Certainty( ReferenceProvenance? provenance ) => provenance?.Certainty switch
    {
        ReferenceCertainty.Observed => ReferenceUiText.SourceCoordinatesObserved,
        ReferenceCertainty.Inferred => ReferenceUiText.SourceCoordinatesInferred,
        ReferenceCertainty.Verified => ReferenceUiText.SourceCoordinatesVerifiedState,
        _ => ReferenceUiText.SourceCoordinatesUnrecorded
    };
}
