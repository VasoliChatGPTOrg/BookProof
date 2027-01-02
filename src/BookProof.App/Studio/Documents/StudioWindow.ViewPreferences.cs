using Vipl.BookProof.Modules;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private sealed record ZoomTarget( ModuleCapability Capability, EditingSession Session, BookSide Side, string? Path );

    private static readonly ModuleCapability PreviewZoom = new( "print-preview-zoom" );

    private bool PreviewOnly => !_closed && !_showPrintEditor && PrintPreviewOffered;

    private DocumentCommand<ZoomTarget, double> ZoomCommand => field ??= CreateZoomCommand();

    private void AttachZoomActions() => _status.OnZoomChanged( () => Events.Start( () => ExecuteAsync( "zoom-active" ) ) );

    private void UpdateZoomStatus()
    {
        if ( PreviewOnly )
        {
            _status.ShowZoom( ( double ) PrintPreview.ShownPercent / DocumentViewState.PercentScale,
                ( double ) PrintPreviewScale.MaximumPercent / DocumentViewState.PercentScale,
                UiText.PrintPreviewCaption,
                ZoomCommand.Unavailable() is null && !FileWriteInProgress );
            return;
        }
        var zoom = State.PdfFocused ? State.PdfView.Zoom :
            State.ActivePath is { } path ? UniformZoomFor( State.ActiveSide, path ) ?? State.ViewFor( State.ActiveSide, path ).Zoom : 1;
        _status.ShowZoom( zoom,
            State.PdfFocused ? PdfViewState.MaximumZoom : DocumentViewState.MaximumZoom,
            State.PdfFocused ? UiText.PDF : UiText.Caption( State.ActiveSide ),
            ZoomCommand.Unavailable() is null && !FileWriteInProgress );
    }

    private ZoomTarget? FocusedZoomTarget()
    {
        if ( _closed )
            return null;
        if ( PreviewOnly )
            return PrintPreview.Plan is null ? null : new( PreviewZoom, Session, BookSide.Revision, null );
        if ( State.PdfFocused )
            return Session.Project.PdfContent.IsDefault ? null : new( PdfZoom.Capability, Session, State.ActiveSide, null );
        return State.ActivePath is { } path && Session.BookFor( State.ActiveSide ) is not null
            ? new( BookZoom.Capability, Session, State.ActiveSide, path )
            : null;
    }

    private DocumentCommand<ZoomTarget, double> CreateZoomCommand()
    {
        var command = new DocumentCommand<ZoomTarget, double>( FocusedZoomTarget, target => target.Capability, () => ShellText.SelectSourceToZoom );
        command.Register( PreviewZoom,
            new( ( _, scale, _ ) =>
        {
            var percent = PrintPreviewScale.Clamp( ( decimal ) scale * DocumentViewState.PercentScale );
            PrintPreview.Change( ( view, _ ) => view with
            {
                Zoom = percent == PrintPreviewScale.ActualSizePercent ? PrintPreviewZoom.ActualSize : PrintPreviewZoom.Custom,
                ZoomPercent = percent
            } );
            return Task.CompletedTask;
        } ) );
        command.Register( PdfZoom.Capability, new( ( _, scale, _ ) =>
        {
            PdfPages.ZoomAtReadingPosition( scale );
            return Task.CompletedTask;
        } ) );
        command.Register( BookZoom.Capability,
            new( ( target, scale, _ ) =>
        {
            // The comparison shares one zoom while the captured document takes part in it; otherwise the book takes the zoom.
            BookZoom.Apply( target.Session, target.Side, scale, target.Path is { } path && UniformZoomFor( target.Side, path ) is not null );
            return RefreshAfterDraftEditAsync();
        } ) );
        return command;
    }

    private async Task SetActiveZoomAsync( double zoom )
    {
        if ( !PreviewOnly )
        {
            CaptureWorkspaceReading();
        }
        await ZoomCommand.ExecuteAsync( zoom );
        UpdateZoomStatus();
    }

    private void RegisterDocumentViewCommands()
    {
        DocumentViewCommands commands = new( () => TabSession, () => PdfFocused, ( side, path ) => Views[ side ].Editors.ContainsKey( path ), UiText.Lookup );
        commands.Register( _commandRouter,
            new(
                choice => Dialogs.SourceViewAsync( this, choice ),
                ( paper, zoom ) => Dialogs.PresentationAsync( this, paper, zoom ),
                CaptureWorkspaceReading,
                RefreshAfterDraftEditAsync,
                message => GlobalStatus.Text = message,
                ApplyWrap,
                SetActiveEditorAsync ) );
        DocumentFlowCommands flow = new( () => TabSession, () => PdfFocused, () => Views[ State.ActiveSide ].DesignFlow is not null, UiText.Lookup,
            () => PrintPreviewOffered );
        flow.Register( _commandRouter, new( RefreshAfterStructureChangeAsync, SetBookScopeAsync, ApplyBoundaries, ApplyEditingGuides,
            message => GlobalStatus.Text = message ) );
        SelectionToolbar.Register( _commandRouter, () =>
        {
            BesideText.Close();
            UpdateEditorContext();
        } );
        Linked.Register( _commandRouter );
        _commandRouter.Register( "zoom-active", () => SetActiveZoomAsync( ZoomSlider.Value / DocumentViewState.PercentScale ), ZoomCommand.Unavailable );
        _commandRouter.Register( "zoom-reset", () => SetActiveZoomAsync( 1 ), ZoomCommand.Unavailable );
    }

    private Book? SelectedSourceBook => PdfFocused ? null : Session.BookFor( State.ActiveSide );

    private bool BookSourceSelected => SelectedSourceBook is not null;

    private string? BookViewUnavailable() => BookSourceSelected ? null : DocumentSurfacesText.SelectABookSourceFirst;

    private string? DesignViewUnavailable() => Selections.ActiveHtml ? null : DocumentSurfacesText.SelectAnHTMLXHTMLBookDocumentFirst;

    private void ApplyWrap( BookSide side, string path, bool wrap )
    {
        Views[ side ].Editors[ path ].WordWrap = wrap;
        UpdateEditorContext();
    }
}
