using Avalonia.VisualTree;
using Vipl.BookProof.DocumentNavigation;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    // Session: reset by CancelPositionStatus.
    private readonly LatestOperation _positionWork = new();
    private bool _positionAfterFileWrite;
    internal Task PositionStatusTask = Task.CompletedTask;

    private void CancelPositionStatus() => _positionWork.Cancel();

    /// <summary>
    /// Holds the position lookup back until the current file write ends. A lookup can build the navigation map, which
    /// parses every document of both books again; the browser runs that on its only thread, where it held a large EPUB
    /// download back.
    /// </summary>
    private void DeferPositionStatus()
    {
        CancelPositionStatus();
        _positionAfterFileWrite = true;
        PositionStatusTask = Task.CompletedTask;
    }

    /// <summary>Resolves the position that a file write held back.</summary>
    private void ResumePositionStatus()
    {
        if ( _positionAfterFileWrite )
        {
            QueuePositionStatus();
        }
    }

    private void QueuePositionStatus()
    {
        if ( _closed || _rendering.Suppressed || _restoringLocations.Suppressed || _capturingWorkspaceReading.Suppressed )
            return;
        if ( FileWriteInProgress )
        {
            DeferPositionStatus();
            return;
        }

        _positionAfterFileWrite = false;
        CancelPositionStatus();
        if ( !PdfFocused && State.ActivePath is { } active && Linked.ReadingInput( State.ActiveSide ) == EditorView.Code && Session.Buffers.Any( b => b.Side == State.ActiveSide && b.Path == active && b.Error is not null ) )
        {
            SetPositionText( UiText.EPUBPositionUnavailableInvalidCode, UiText.TheSourceDraftIsInvalidPrintedPagePositionsAre );
            PositionStatusTask = Task.CompletedTask;
            return;
        }
        if ( PdfFocused )
        {
            SetPositionText( UiText.Format( UiText.EPUBPResolving, PdfIndex() ), Session.Project.PdfName ?? PdfEvidenceText.NoPDFLoaded2 );
            if ( Session.Project.PdfContent.IsDefault )
            {
                SetPositionText( PdfEvidenceText.NoPDFLoaded2, UiText.OpenAPDFReference );
                PositionStatusTask = Task.CompletedTask;
                return;
            }
        }
        else if ( State.ActivePath is null || Session.BookFor( State.ActiveSide ) is null )
        {
            SetPositionText( "", UiText.NoBookPosition );
            PositionStatusTask = Task.CompletedTask;
            return;
        }
        PositionStatusTask = ResolvePositionStatusAsync( _positionWork.Begin() );
    }

    private string PdfIndex() => Session.Project.PdfContent.IsDefault ? UiText.PdfPositionNotLoaded :
        UiText.Format( UiText.PhysicalPdfIndex, Session.Project.PdfPage, _scan.PageCount );

    private void SetPositionText( string text, string detail )
    {
        PositionStatus.MaxWidth = Bounds.Width < Options.Window.CompactStatusBreakpoint ? Options.Window.CompactStatusWidth : Options.Window.FullStatusWidth;
        PositionStatus.Text = text;
        PositionStatus.IsVisible = text.Length > 0;
        Describe( PositionStatus, text, detail );
    }

    private async Task ResolvePositionStatusAsync( LatestOperation.Ticket operation )
    {
        using var lifetime = operation;
        var ct = operation.Token;
        try
        {
            await Task.Delay( Options.Timing.PositionMilliseconds, ct );
            var pdfFocused = PdfFocused;
            var side = State.ActiveSide;
            var path = State.ActivePath;
            var physical = Session.Project.PdfPage;
            var reading = !pdfFocused && _syncReading.GetValueOrDefault( side );
            if ( reading && State.ReadingResources.TryGetValue( side, out var readingPath ) )
            {
                path = readingPath;
            }

            var ( location, _ ) = NavigationPosition( side, path, reading );
            if ( !pdfFocused && ( location is null || path is null ) )
            {
                SetPositionText( UiText.EPUBPositionUnknown, UiText.SelectTextOrNavigateToASupportedParagraph );
                return;
            }
            var buffer = pdfFocused ? null : Session.FindBuffer( side, path );
            if ( buffer?.Error is not null && Linked.ReadingInput( side ) == EditorView.Code )
            {
                SetPositionText( UiText.EPUBPositionUnavailableInvalidCode, UiText.TheSourceDraftIsInvalidPrintedPagePositionsAre );
                return;
            }
            var map = await GetNavigationMapAsync( ct );
#if BOOKPROOF_REFERENCES
            var references = pdfFocused || location is null || path is null ? [] : await CanonicalReferencesAsync( side, path, location, ct );
#else
            ImmutableArray<string> references = [];
#endif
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
            var failure = OperationFailure( ex, UiText.Document, UiText.PositionLookupFailed );
            if ( !ct.IsCancellationRequested && failure is not null )
            {
                SetPositionText( UiText.PositionUnavailable, failure );
            }
        }
    }

    private ( DocumentLocation? Location, double Fraction ) NavigationPosition( BookSide side, string? path, bool reading )
    {
        if ( path is null )
            return default;
        var view = State.ViewFor( side, path );
        var viewport = view.Reading;
        return reading ? ( viewport?.Location, viewport?.Fraction ?? 0 ) : ( view.Position ?? viewport?.Location, 0 );
    }

    private void ShowPdfPosition( NavigationMap map, int physical )
    {
        var mapping = Session.Project.PageMapping;
        var markers = map.PrintedPagesOn( physical, mapping );
        var ( printed, markerDetail ) = markers switch
        {
            [ var page ] => ( UiText.Format( ControlsText.PdfPositionLabel, page.Label ), UiText.Format( UiText.OriginalPrintedPageDetail, page.Label, page.Document, page.Key ) ),
            [] => ( UiText.PdfPositionUnmapped, UiText.MissingOriginalPrintedPage ),
            _ => ( UiText.PdfPositionAmbiguous, UiText.AmbiguousOriginalPrintedPage )
        };
        var text = JoinPosition( PdfIndex(), printed );
        var detail = UiText.Format( UiText.PhysicalPdfIndexDetail, physical, _scan.PageCount, markerDetail );
        if ( markers is [ var marker ] && map.FromPrintedPage( marker, BookSide.Original )?.Location is { } target )
        {
            text = JoinPosition( text, UiText.Format( UiText.ParagraphNumber, target.BlockIndex + 1 ) );
            detail += "\n" + UiText.Format( UiText.OriginalSourcePositionDetail, target.Path, target.BlockIndex + 1 );
        }
        SetPositionText( text, detail );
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
        var paragraph = normalized.BlockIndex is { } block ? UiText.Format( UiText.ParagraphNumber, block + 1 ) : UiText.ParagraphPositionUnknown;
        var text = JoinPosition( reading ? UiText.Format( UiText.ReadingPosition, paragraph ) : paragraph,
            UiText.Format( ControlsText.PdfPositionLabel, marker?.Label ?? UiText.PrintedLabelUnknown ) );

        var canonical = references.IsEmpty ? null : string.Join( " · ", references );
        if ( canonical is not null )
        {
            text = JoinPosition( text, UiText.Format( UiText.CanonicalReferencePosition, canonical ) );
        }

        var hasPdf = !Session.Project.PdfContent.IsDefault;
        if ( State is { Mode: WorkMode.Compare, ThreeWay: true } && hasPdf )
        {
            text = JoinPosition( text, PdfIndex() );
        }

        var detail = UiText.Format( UiText.BookSourcePositionDetail, UiText.Caption( side ), location.Path, marker is null
            ? UiText.MissingPrintedPageAtPosition : UiText.Format( UiText.PrintedPageAtPosition, marker.Label, marker.Key ) );
        var ( sheet, sheetDetail ) = RenderedSheet( normalized, reading );
        if ( sheet is not null )
        {
            text = JoinPosition( text, sheet );
        }
        if ( path != State.ActivePath )
        {
            text = JoinPosition( Path.GetFileName( path ), text );
        }
        SetPositionText( text,
            string.Join( "\n",
                new[]
        {
            detail,
            canonical is null ? null : UiText.Format( UiText.CanonicalReferencePositionDetail, canonical ),
            sheetDetail,
            invalidDraft ? UiText.InvalidCodeDesignPositionDetail : null,
            hasPdf ? UiText.Format( UiText.ManualPhysicalPageDetail, physical, _scan.PageCount ) : null
        }.OfType<string>() ) );
    }

    private ( string? Caption, string? Detail ) RenderedSheet( DocumentLocation location, bool reading )
    {
        if ( location.BlockIndex is not { } index || !Views[ location.Side ].TryGetLaidOutDesignBlock( ( location.Path, index ), out var target )
            || target.GetVisualAncestors().OfType<DocumentFlowPanel>().FirstOrDefault() is not { } flow )
            return default;
        var y = reading ? target.GetVisualAncestors().OfType<ScrollViewer>().FirstOrDefault()?.Offset.Y ?? 0 : target.TranslatePoint( default, flow )?.Y ?? 0;
        return flow.SheetAt( y ) is { } sheet
            ? ( UiText.Format( UiText.RenderedSheetPosition, sheet, flow.PageCount ), UiText.Format( UiText.RenderedSheetPositionDetail, sheet, flow.PageCount ) )
            : ( null, UiText.ContinuousPositionDetail );
    }

    private static string JoinPosition( string first, string second ) => UiText.Format( ControlsText.CombinedPositions, first, second );
}
