using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.App.Dialogs.Coordinates;

/// <summary>A coordinate of the chosen scheme as the dialog lists it, with the state the revision gives it.</summary>
internal sealed record SourceCoordinateRow( ReferenceCoordinateState State, string Text )
{
    public override string ToString() => Text;
}

/// <summary>
/// The capture and verification operations of the source coordinates dialog (#607) on one session and one loaded scan. Every change is
/// one <see cref="EditingSession.ChangeReferences"/> transaction against the library it was prepared from, so it is one Undo step and a
/// stale library is refused; the scan bytes and its text layer are only read. Each operation answers with the status to show.
/// </summary>
internal sealed class SourceCoordinateWorkbench( EditingSession session, string scan, string scanName, PdfTextLayer? text, int pdfPage )
{
    internal EditingSession Session => session;

    internal int PdfPage => pdfPage;

    internal string ScanName => scanName;

    internal ImmutableArray<ReferenceScheme> Schemes => session.Project.References.Schemes;

    private ReferenceSystemLibrary Library => session.Project.References;

    /// <summary>The coordinates of a scheme in library order, described for the list.</summary>
    internal ImmutableArray<SourceCoordinateRow> Rows( string scheme )
    {
        if ( Library.FindScheme( scheme ) is not { } definition || session.Project.After is not { } revision )
            return [];

        return [ .. Library.Resolve( revision )
            .Where( state => state.Coordinate.Scheme == scheme )
            .Select( state => new SourceCoordinateRow( state, Describe( definition, state ) ) ) ];
    }

    internal string Summary( string scheme )
    {
        var rows = Rows( scheme );
        return UiText.Format( ReferenceUiText.SourceCoordinatesSummary,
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
    internal ( string Status, string? Scheme ) Define( string name, string prefix )
    {
        try
        {
            var current = Library;
            var ( defined, id ) = ReferenceCapture.DefineScanScheme( current, name, prefix, session.Project.After?.Title ?? scanName, scanName );
            session.ChangeReferences( current, defined );
            return ( UiText.Format( ReferenceUiText.SourceCoordinatesDefined, name.Trim() ), id );
        }
        catch ( Exception error ) when ( error is BookOperationRefusedException or InvalidDataException )
        {
            return ( error.Message, null );
        }
    }

    /// <summary>
    /// Reads the scheme's markers from the text layer and places them off the UI thread, then commits them as one step against the library
    /// they were prepared from.
    /// </summary>
    internal async Task<string> ImportAsync( string scheme, CancellationToken ct = default )
    {
        if ( Library.FindScheme( scheme ) is not { } definition || session.Project.After is not { } revision )
            return ErrorText.ReferenceSchemeNotFound;
        if ( ScanMarkerReader.ModeOf( definition ) == ScanMarkerMode.Unsupported )
            return ReferenceUiText.SourceCoordinatesUnsupported;
        if ( text is not { HasText: true } layer )
            return ReferenceUiText.SourceCoordinatesNoText;

        var current = Library;
        var source = ReferenceCapture.SourceTitled( current, scanName ) ?? definition.Source;
        var result = await Task.Run( () => ReferenceCapture.Import( current, revision, ScanMarkerReader.Read( layer, definition, ct ).Markers, scan, source, ct ), ct );
        return Commit( current,
            result.Library,
            () => UiText.Format( ReferenceUiText.SourceCoordinatesImported,
                scanName,
                result.Count( ScanMarkerOutcome.Added ),
                result.Count( ScanMarkerOutcome.AlreadyCaptured ),
                result.Count( ScanMarkerOutcome.Confirmed ),
                result.Count( ScanMarkerOutcome.Conflict ),
                result.Markers.Count( marker => marker.Outcome == ScanMarkerOutcome.Added && marker.Placement != ScanMarkerPlacementStatus.Placed ) ) );
    }

    internal string Verify( ReferenceCoordinate coordinate ) => Commit( Library, library => ReferenceCapture.Verify( library, coordinate.Id ),
        () => UiText.Format( ReferenceUiText.SourceCoordinatesVerifiedStatus, Format( coordinate.Scheme, coordinate.Label ) ) );

    internal string Correct( ReferenceCoordinate coordinate, string written )
    {
        if ( Library.FindScheme( coordinate.Scheme )?.Parse( written.Trim() ) is not { } label )
            return UiText.Format( ReferenceUiText.SourceCoordinatesLabelUnreadable, written.Trim() );

        return Commit( Library, library => ReferenceCapture.Correct( library, coordinate.Id, label ), () => UiText.Format( ReferenceUiText.SourceCoordinatesCorrected, Format( coordinate.Scheme, label ) ) );
    }

    /// <summary>Adds a verified label on the scan page shown, without a place in the text; Import or a later placement locates it.</summary>
    internal string Assign( string scheme, string written )
    {
        if ( Library.FindScheme( scheme )?.Parse( written.Trim() ) is not { } label )
            return UiText.Format( ReferenceUiText.SourceCoordinatesLabelUnreadable, written.Trim() );

        var source = ReferenceCapture.SourceTitled( Library, scanName );
        return Commit( Library,
            library => ReferenceCapture.Assign( library, scheme, label, null, scan, pdfPage, source ).Library,
            () => UiText.Format( ReferenceUiText.SourceCoordinatesAssigned, Format( scheme, label ), pdfPage ) );
    }

    internal string Format( string scheme, ReferenceLabel label ) => Library.FindScheme( scheme )?.Format( label ) ?? string.Join( " ", label.Values );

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
    /// The label with its other readings, its certainty, the scan page and printed page it was read on with the exact text read when that
    /// differs, and its place in the text.
    /// </summary>
    private string Describe( ReferenceScheme scheme, ReferenceCoordinateState state )
    {
        var coordinate = state.Coordinate;
        var provenance = coordinate.Provenance;
        List<string> parts = [ scheme.Format( coordinate.Label ), Certainty( provenance ) ];
        if ( state.Uncertain )
        {
            parts.Add( UiText.Format( ReferenceUiText.SourceCoordinatesAlso, string.Join( ", ", coordinate.Alternatives.Select( scheme.Format ) ) ) );
        }
        if ( state.Duplicate )
        {
            parts.Add( ReferenceUiText.SourceCoordinatesDuplicate );
        }

        parts.Add( provenance?.PdfPage is { } page ? UiText.Format( ReferenceUiText.SourceCoordinatesPdfPage, page ) : ReferenceUiText.SourceCoordinatesNoScanPage );
        if ( provenance?.PdfPage is not null )
        {
            parts.Add( provenance.PrintedPage is { } printed ? UiText.Format( ReferenceUiText.SourceCoordinatesPrinted, printed ) : ReferenceUiText.SourceCoordinatesNoPrinted );
        }
        if ( provenance?.ScanOf( scan ) == ReferenceEvidenceScan.OtherScan )
        {
            parts.Add( ReferenceUiText.SourceCoordinatesOtherScan );
        }
        if ( provenance is { Evidence: { } evidence } && provenance.Misread( scheme, coordinate.Label ) )
        {
            parts.Add( UiText.Format( ReferenceUiText.SourceCoordinatesReadAs, evidence ) );
        }

        parts.Add( state.Status switch
        {
            ReferenceCoordinateStatus.Resolved => UiText.Format( ReferenceUiText.SourceCoordinatesPlaced, coordinate.Anchor!.Path, coordinate.Anchor.Text ),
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
