using Vipl.BookProof.DocumentNavigation;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Navigation;

/// <summary>The current book, scan and rendering capabilities of a position indicator.</summary>
public interface IPositionStatusHost
{
    EditingSession Session { get; }
    WorkspaceState State { get; }
    bool Suspended { get; }
    bool Writing { get; }
    bool PdfFocused { get; }
    int PageCount { get; }
    int DelayMilliseconds { get; }
    string NoPdf { get; }

    bool UsesCode( BookSide side );

    bool IsReading( BookSide side );

    Task<NavigationMap> MapAsync( CancellationToken ct );

    Task<ImmutableArray<string>> ReferencesAsync( BookSide side, string path, DocumentLocation location, CancellationToken ct );

    ( string? Caption, string? Detail ) RenderedSheet( DocumentLocation location, bool reading );

    /// <summary>How far the reader is through the book, in the workspace that is made for reading.</summary>
    ( string? Caption, string? Detail ) Progress();

    /// <summary>The reader has stayed at a place of the book for a moment.</summary>
    void BookPlaceReached();

    void Show( string text, string detail );

    string? Failure( Exception exception, string context );
}

/// <summary>Resolves the active source or scan to a printed position and ignores superseded map lookups.</summary>
public sealed class PositionStatusPresenter( IPositionStatusHost host ) : IDisposable
{
    private EditingSession Session => host.Session;

    private WorkspaceState State => host.State;

    private bool PdfFocused => host.PdfFocused;

    public void Dispose() => _positionWork.Dispose();

    // Session: reset by Cancel.
    private readonly LatestOperation _positionWork = new();
    private bool _positionAfterFileWrite;

    public Task Pending { get; private set; } = Task.CompletedTask;

    public void Cancel() => _positionWork.Cancel();

    /// <summary>
    /// Holds the position lookup back until the current file write ends. A lookup can build the navigation map, which
    /// parses every document of both books again; the browser runs that on its only thread, where it held a large EPUB
    /// download back.
    /// </summary>
    public void Defer()
    {
        Cancel();
        _positionAfterFileWrite = true;
        Pending = Task.CompletedTask;
    }

    /// <summary>Resolves the position that a file write held back.</summary>
    public void Resume()
    {
        if ( _positionAfterFileWrite )
        {
            Queue();
        }
    }

    public void Queue()
    {
        if ( host.Suspended )
            return;
        if ( host.Writing )
        {
            Defer();
            return;
        }

        _positionAfterFileWrite = false;
        Cancel();
        if ( !PdfFocused && State.ActivePath is { } active && host.UsesCode( State.ActiveSide ) && Session.Buffers.Any( b => b.Side == State.ActiveSide && b.Path == active && b.Error is not null ) )
        {
            host.Show( NavigationText.EPUBPositionUnavailableInvalidCode, NavigationText.TheSourceDraftIsInvalidPrintedPagePositionsAre );
            Pending = Task.CompletedTask;
            return;
        }
        if ( PdfFocused )
        {
            host.Show( ControlsText.Format( NavigationText.EPUBPResolving, PdfIndex() ), Session.Project.PdfName ?? host.NoPdf );
            if ( Session.Project.PdfContent.IsDefault )
            {
                host.Show( host.NoPdf, NavigationText.OpenAPDFReference );
                Pending = Task.CompletedTask;
                return;
            }
        }
        else if ( State.ActivePath is null || Session.BookFor( State.ActiveSide ) is null )
        {
            host.Show( "", NavigationText.NoBookPosition );
            Pending = Task.CompletedTask;
            return;
        }
        Pending = ResolvePositionStatusAsync( _positionWork.Begin() );
    }

    private string PdfIndex() => Session.Project.PdfContent.IsDefault ? NavigationText.PdfPositionNotLoaded :
        ControlsText.Format( NavigationText.PhysicalPdfIndex, Session.Project.PdfPage, host.PageCount );

    private async Task ResolvePositionStatusAsync( LatestOperation.Ticket operation )
    {
        using var lifetime = operation;
        var ct = operation.Token;
        try
        {
            await Task.Delay( host.DelayMilliseconds, ct );
            var pdfFocused = PdfFocused;
            var side = State.ActiveSide;
            var physical = Session.Project.PdfPage;
            var reading = !pdfFocused && host.IsReading( side );
            var ( path, location, _ ) = DocumentPosition.Resolve( State, side, State.ActivePath, reading );
            if ( !pdfFocused )
            {
                host.BookPlaceReached();
            }

            if ( !pdfFocused && ( location is null || path is null ) )
            {
                host.Show( NavigationText.EPUBPositionUnknown, NavigationText.SelectTextOrNavigateToASupportedParagraph );
                return;
            }
            var buffer = pdfFocused ? null : Session.FindBuffer( side, path );
            if ( buffer?.Error is not null && host.UsesCode( side ) )
            {
                host.Show( NavigationText.EPUBPositionUnavailableInvalidCode, NavigationText.TheSourceDraftIsInvalidPrintedPagePositionsAre );
                return;
            }
            var map = await host.MapAsync( ct );
            var references = pdfFocused || location is null || path is null ? [] : await host.ReferencesAsync( side, path, location, ct );
            ct.ThrowIfCancellationRequested();
            if ( pdfFocused != PdfFocused || side != State.ActiveSide || physical != Session.Project.PdfPage )
                return;
            if ( pdfFocused )
            {
                ShowPdfPosition( map, physical );
            }
            else
            {
                ShowBookPosition( map, location!, reading, path!, physical, buffer?.Error is not null, references );
            }
        }
        catch ( OperationCanceledException )
        {
        }
        catch ( Exception ex )
        {
            var failure = host.Failure( ex, NavigationText.PositionLookupFailed );
            if ( !ct.IsCancellationRequested && failure is not null )
            {
                host.Show( NavigationText.PositionUnavailable, failure );
            }
        }
    }

    private void ShowPdfPosition( NavigationMap map, int physical )
    {
        var mapping = Session.Project.PageMapping;
        var markers = map.PrintedPagesOn( physical, mapping );
        var ( printed, markerDetail ) = markers switch
        {
            [ var page ] => ( ControlsText.Format( ControlsText.PdfPositionLabel, page.Label ), ControlsText.Format( NavigationText.OriginalPrintedPageDetail, page.Label, page.Document, page.Key ) ),
            [] => ( NavigationText.PdfPositionUnmapped, NavigationText.MissingOriginalPrintedPage ),
            _ => ( NavigationText.PdfPositionAmbiguous, NavigationText.AmbiguousOriginalPrintedPage )
        };
        var text = JoinPosition( PdfIndex(), printed );
        var detail = ControlsText.Format( NavigationText.PhysicalPdfIndexDetail, physical, host.PageCount, markerDetail );
        if ( markers is [ var marker ] && map.FromPrintedPage( marker, BookSide.Original )?.Location is { } target )
        {
            text = JoinPosition( text, ControlsText.Format( NavigationText.ParagraphNumber, target.BlockIndex + 1 ) );
            detail += "\n" + ControlsText.Format( NavigationText.OriginalSourcePositionDetail, target.Path, target.BlockIndex + 1 );
        }
        host.Show( text, detail );
    }

    /// <param name="map">The map that relates the book's source and printed positions.</param>
    /// <param name="location">The source position whose status is shown.</param>
    /// <param name="reading">Whether the location comes from the reading view.</param>
    /// <param name="path">The source path displayed in the position detail.</param>
    /// <param name="physical">The physical page number, when available.</param>
    /// <param name="invalidDraft">Whether the source has an invalid draft.</param>
    /// <param name="references">The canonical references at the place (#608), shown apart from the source and print pages; empty unless chosen.</param>
    private void ShowBookPosition( NavigationMap map, DocumentLocation location, bool reading, string path, int physical, bool invalidDraft, ImmutableArray<string> references )
    {
        var side = location.Side;
        var normalized = map.Map( location, side )?.Location ?? location;
        var marker = map.SourcePageAt( location );
        var paragraph = normalized.BlockIndex is { } block ? ControlsText.Format( NavigationText.ParagraphNumber, block + 1 ) : NavigationText.ParagraphPositionUnknown;
        var text = JoinPosition( reading ? ControlsText.Format( NavigationText.ReadingPosition, paragraph ) : paragraph,
            ControlsText.Format( ControlsText.PdfPositionLabel, marker?.Label ?? NavigationText.PrintedLabelUnknown ) );

        var canonical = references.IsEmpty ? null : string.Join( " · ", references );
        if ( canonical is not null )
        {
            text = JoinPosition( text, ControlsText.Format( NavigationText.CanonicalReferencePosition, canonical ) );
        }

        var hasPdf = !Session.Project.PdfContent.IsDefault;
        if ( State is { Mode: WorkMode.Compare, ThreeWay: true } && hasPdf )
        {
            text = JoinPosition( text, PdfIndex() );
        }

        var detail = ControlsText.Format( NavigationText.BookSourcePositionDetail,
            side == BookSide.Original ? ControlsText.Original : ControlsText.Revision,
            location.Path,
            marker is null
            ? NavigationText.MissingPrintedPageAtPosition : ControlsText.Format( NavigationText.PrintedPageAtPosition, marker.Label, marker.Key ) );
        var ( sheet, sheetDetail ) = host.RenderedSheet( normalized, reading );
        if ( sheet is not null )
        {
            text = JoinPosition( text, sheet );
        }
        var ( progress, progressDetail ) = host.Progress();
        if ( progress is not null )
        {
            text = JoinPosition( text, progress );
        }
        if ( path != State.ActivePath )
        {
            text = JoinPosition( Path.GetFileName( path ), text );
        }
        host.Show( text,
            string.Join( "\n",
                new[]
        {
            detail,
            canonical is null ? null : ControlsText.Format( NavigationText.CanonicalReferencePositionDetail, canonical ),
            sheetDetail,
            progressDetail,
            invalidDraft ? NavigationText.InvalidCodeDesignPositionDetail : null,
            hasPdf ? ControlsText.Format( NavigationText.ManualPhysicalPageDetail, physical, host.PageCount ) : null
        }.OfType<string>() ) );
    }

    private static string JoinPosition( string first, string second ) => ControlsText.Format( ControlsText.CombinedPositions, first, second );
}
