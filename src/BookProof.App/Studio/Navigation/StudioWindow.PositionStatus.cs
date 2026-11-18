using Avalonia.VisualTree;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private readonly LatestOperation _positionWork = new();
    internal Task PositionStatusTask = Task.CompletedTask;

    private void CancelPositionStatus() => _positionWork.Cancel();

    private void QueuePositionStatus()
    {
        if ( Mockup || _closed || _rendering || _restoringLocations || _capturingWorkspaceReading )
            return;
        CancelPositionStatus();
        if ( !_pdfFocused && State.ActivePath is { } active && ReadingInput( State.ActiveSide ) == EditorView.Code && Session.Buffers.Any( b => b.Side == State.ActiveSide && b.Path == active && b.Error is not null ) )
        {
            SetPositionText( UiText.EPUBPositionUnavailableInvalidCode, UiText.TheSourceDraftIsInvalidPrintedPagePositionsAre );
            PositionStatusTask = Task.CompletedTask;
            return;
        }
        if ( _pdfFocused )
        {
            SetPositionText( UiText.Format( UiText.EPUBPResolving, PdfIndex() ), Session.Project.PdfName ?? UiText.NoPDFLoaded2 );
            if ( Session.Project.PdfContent.IsDefault )
            {
                SetPositionText( UiText.NoPDFLoaded2, UiText.OpenAPDFReference );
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
        UiText.Format( UiText.PhysicalPdfIndex, Session.Project.PdfPage, _livePdfCount );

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
            var pdfFocused = _pdfFocused;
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
            var buffer = pdfFocused ? null : Session.Buffers.FirstOrDefault( b => b.Side == side && b.Path == path );
            if ( buffer?.Error is not null && ReadingInput( side ) == EditorView.Code )
            {
                SetPositionText( UiText.EPUBPositionUnavailableInvalidCode, UiText.TheSourceDraftIsInvalidPrintedPagePositionsAre );
                return;
            }
            var map = await GetNavigationMapAsync( ct );
            ct.ThrowIfCancellationRequested();
            if ( pdfFocused != _pdfFocused || side != State.ActiveSide || physical != Session.Project.PdfPage )
                return;
            if ( pdfFocused )
            {
                ShowPdfPosition( map, physical );
            }
            else
            {
                ShowBookPosition( map, location!, reading, path!, physical, buffer?.Error is not null );
            }
        }
        catch ( OperationCanceledException )
        {
        }
        catch ( Exception ex )
        {
            if ( !ct.IsCancellationRequested )
            {
                SetPositionText( UiText.PositionUnavailable, UiText.Format( UiText.PositionLookupFailed, ex.Message ) );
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
        var markers = map.OriginalPages.Where( page => mapping.Resolve( page, map.OriginalPages ) == physical ).ToArray();
        var target = map.FromPdf( physical, mapping, BookSide.Original )?.Location;
        var ( printed, markerDetail ) = markers switch
        {
            [ var page ] => ( UiText.Format( UiText.PdfPositionLabel, page.Label ), UiText.Format( UiText.OriginalPrintedPageDetail, page.Label, page.Document, page.Key ) ),
            [] => ( UiText.PdfPositionUnmapped, UiText.MissingOriginalPrintedPage ),
            _ => ( UiText.PdfPositionAmbiguous, UiText.AmbiguousOriginalPrintedPage )
        };
        var text = JoinPosition( PdfIndex(), printed );
        var detail = UiText.Format( UiText.PhysicalPdfIndexDetail, physical, _livePdfCount, markerDetail );
        if ( target is not null )
        {
            text = JoinPosition( text, UiText.Format( UiText.ParagraphNumber, target.BlockIndex + 1 ) );
            detail += "\n" + UiText.Format( UiText.OriginalSourcePositionDetail, target.Path, target.BlockIndex + 1 );
        }
        SetPositionText( text, detail );
    }

    private void ShowBookPosition( NavigationMap map, DocumentLocation location, bool reading, string path, int physical, bool invalidDraft )
    {
        var side = location.Side;
        var normalized = map.Map( location, side )?.Location ?? location;
        var marker = map.SourcePageAt( location );
        var paragraph = normalized.BlockIndex is { } block ? UiText.Format( UiText.ParagraphNumber, block + 1 ) : UiText.ParagraphPositionUnknown;
        var text = JoinPosition( reading ? UiText.Format( UiText.ReadingPosition, paragraph ) : paragraph,
            UiText.Format( UiText.PdfPositionLabel, marker?.Label ?? UiText.PrintedLabelUnknown ) );

        var hasPdf = !Session.Project.PdfContent.IsDefault;
        if ( State.Mode == WorkMode.Compare && State.ThreeWay && hasPdf )
        {
            text = JoinPosition( text, PdfIndex() );
        }

        var detail = UiText.Format( UiText.BookSourcePositionDetail, SideCaption( side ), location.Path, marker is null
            ? UiText.MissingPrintedPageAtPosition : UiText.Format( UiText.PrintedPageAtPosition, marker.Label, marker.Key ) );
        var ( sheet, sheetDetail ) = RenderedSheet( normalized, reading );
        if ( sheet is not null )
        {
            text = JoinPosition( text, sheet );
        }
        if ( path != State.ActivePath )
        {
            text = JoinPosition( System.IO.Path.GetFileName( path ), text );
        }
        SetPositionText( text,
            string.Join( "\n",
                new[]
        {
            detail, sheetDetail,
            invalidDraft ? UiText.InvalidCodeDesignPositionDetail : null,
            hasPdf ? UiText.Format( UiText.ManualPhysicalPageDetail, physical, _livePdfCount ) : null
        }.OfType<string>() ) );
    }

    private ( string? Caption, string? Detail ) RenderedSheet( DocumentLocation location, bool reading )
    {
        if ( location.BlockIndex is not { } index || !Views[ location.Side ].TryGetDesignBlock( ( location.Path, index ), out var target )
            || target.GetVisualAncestors().OfType<DocumentFlowPanel>().FirstOrDefault() is not { } flow )
            return default;
        var y = reading ? target.GetVisualAncestors().OfType<ScrollViewer>().FirstOrDefault()?.Offset.Y ?? 0 : target.TranslatePoint( default, flow )?.Y ?? 0;
        return flow.SheetAt( y ) is { } sheet
            ? ( UiText.Format( UiText.RenderedSheetPosition, sheet, flow.PageCount ), UiText.Format( UiText.RenderedSheetPositionDetail, sheet, flow.PageCount ) )
            : ( null, UiText.ContinuousPositionDetail );
    }

    private static string JoinPosition( string first, string second ) => UiText.Format( UiText.CombinedPositions, first, second );

    private static string SideCaption( BookSide side ) => side == BookSide.Original ? UiText.Original : UiText.Revision;
}
