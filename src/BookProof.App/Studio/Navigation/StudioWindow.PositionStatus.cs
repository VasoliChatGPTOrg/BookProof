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
            SetPositionText( "EPUB position unavailable · invalid Code", "The source draft is invalid. Printed-page positions are not guessed from its last-valid preview." );
            PositionStatusTask = Task.CompletedTask;
            return;
        }
        if ( _pdfFocused )
        {
            SetPositionText( PdfIndex() + " · EPUB p. resolving", Session.Project.PdfName ?? "No PDF loaded" );
            if ( Session.Project.PdfContent.IsDefault )
            {
                SetPositionText( "No PDF loaded", "Open a PDF reference." );
                PositionStatusTask = Task.CompletedTask;
                return;
            }
        }
        else if ( State.ActivePath is null || Session.BookFor( State.ActiveSide ) is null )
        {
            SetPositionText( "", "No book position." );
            PositionStatusTask = Task.CompletedTask;
            return;
        }
        PositionStatusTask = ResolvePositionStatusAsync( _positionWork.Begin() );
    }

    private string PdfIndex() => Session.Project.PdfContent.IsDefault ? "PDF not loaded" : $"PDF page {Session.Project.PdfPage}/{_livePdfCount}";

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

            var view = path is null ? null : State.ViewFor( side, path );
            var location = reading ? view?.Reading?.Location : view?.Position ?? view?.Reading?.Location;
            if ( !pdfFocused && ( location is null || path is null ) )
            {
                SetPositionText( "EPUB position unknown", "Select text or navigate to a supported paragraph." );
                return;
            }
            var buffer = pdfFocused ? null : Session.Buffers.FirstOrDefault( b => b.Side == side && b.Path == path );
            if ( buffer?.Error is not null && ReadingInput( side ) == EditorView.Code )
            {
                SetPositionText( "EPUB position unavailable · invalid Code", "The source draft is invalid. Printed-page positions are not guessed from its last-valid preview." );
                return;
            }
            var map = await GetNavigationMapAsync( ct );
            ct.ThrowIfCancellationRequested();
            if ( pdfFocused != _pdfFocused || side != State.ActiveSide || physical != Session.Project.PdfPage )
                return;
            if ( pdfFocused )
            {
                var markers = map.OriginalPages.Where( p => Session.Project.PageMapping.Resolve( p, map.OriginalPages ) == physical ).ToArray();
                var target = map.FromPdf( physical, Session.Project.PageMapping, BookSide.Original )?.Location;
                var printed = markers.Length == 1 ? "EPUB p. " + markers[ 0 ].Label : markers.Length == 0 ? "EPUB p. unmapped" : "EPUB p. ambiguous";
                var text = PdfIndex() + " · " + printed;
                if ( target is not null )
                {
                    text += " · ¶" + ( target.BlockIndex + 1 );
                }

                var detail = "Physical PDF index: " + physical + " of " + _livePdfCount + ". " + ( markers.Length == 1 ? "Printed original EPUB label: " + markers[ 0 ].Label + "; source: " + markers[ 0 ].Document + "; marker: " + markers[ 0 ].Key :
                                    markers.Length == 0 ? "No original EPUB marker resolves to this physical page." : "More than one original EPUB marker resolves to this physical page; no unique source location is claimed." );
                if ( target is not null )
                {
                    detail += "\nOriginal source: " + target.Path + "; supported paragraph/block: " + ( target.BlockIndex + 1 ) + ".";
                }

                SetPositionText( text, detail );
                return;
            }
            var normalized = map.Map( location!, side )?.Location ?? location!;
            var marker = map.SourcePageAt( location! );
            var paragraph = normalized.BlockIndex is { } block ? "¶" + ( block + 1 ) : "Paragraph unknown";
            var result = ( reading ? "Reading " : "" ) + paragraph + " · EPUB p. " + ( marker?.Label ?? "unknown" );
            if ( State.Mode == WorkMode.Compare && State.ThreeWay && !Session.Project.PdfContent.IsDefault )
            {
                result += " · " + PdfIndex();
            }

            var info = $"{side} source: {location!.Path}. " + ( marker is null ? "No printed EPUB page marker at this location." : "Printed EPUB label: " + marker.Label + "; marker: " + marker.Key + "." );
            if ( normalized.BlockIndex is { } index && Views[ side ].DesignBlocks.TryGetValue( ( normalized.Path, index ), out var targetBlock ) && targetBlock.GetVisualAncestors().OfType<DocumentFlowPanel>().FirstOrDefault() is { } flow )
            {
                var y = reading ? targetBlock.GetVisualAncestors().OfType<ScrollViewer>().FirstOrDefault()?.Offset.Y ?? 0 : targetBlock.TranslatePoint( default, flow )?.Y ?? 0;
                if ( flow.SheetAt( y ) is { } sheet )
                {
                    result += $" · Editor sheet {sheet}/{flow.PageCount}";
                    info += $"\nRendered editor sheet: {sheet} of {flow.PageCount}; this is view-only pagination.";
                }
                else
                {
                    info += "\nContinuous editor flow has no rendered sheet number.";
                }
            }
            if ( path != State.ActivePath )
            {
                result = System.IO.Path.GetFileName( path ) + " · " + result;
            }

            if ( buffer?.Error is not null )
            {
                info += "\nPosition describes the last-valid Design preview; its Code draft is invalid.";
            }

            if ( !Session.Project.PdfContent.IsDefault )
            {
                info += "\nSelected physical PDF page: " + physical + " of " + _livePdfCount + "; it can remain independent in Manual mode.";
            }

            SetPositionText( result, info );
        }
        catch ( OperationCanceledException )
        {
        }
        catch ( Exception ex )
        {
            if ( !ct.IsCancellationRequested )
            {
                SetPositionText( "Position unavailable", "Position lookup failed: " + ex.Message );
            }
        }
    }
}
