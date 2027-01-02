using Avalonia.Media.Imaging;
using Vipl.BookProof.BookModel.Localization;

namespace Vipl.BookProof.PdfEvidence;

public sealed partial class PdfPagePresenter
{
    private ScrollViewer LivePdfContinuous()
    {
        DisplayedImage = null;
        _livePdfViewport = null;
        var view = Continuous = new PdfContinuousView( Scan.PageSizes, StudioLayout.Number( "PdfContinuous.PageGap" ), RenderContinuousPdfPageAsync );
        host.OnDetach( () =>
        {
            view.Dispose();
            if ( ReferenceEquals( Continuous, view ) )
            {
                Continuous = null;
            }
        } );
        view.Viewport.SizeChanged += ( _, _ ) => ApplyLivePdfZoom();
        view.Viewport.ScrollChanged += ( _, _ ) => CapturePdfReading();
        view.PageChanged += ShowContinuousPdfPage;
        view.ScrollToPage( Session.Project.PdfPage, State.PdfView.Page == Session.Project.PdfPage ? State.PdfView.ViewportY : 0 );
        ShowPassage();
        return view.Viewport;
    }

    private async Task<Bitmap?> RenderContinuousPdfPageAsync( int page, CancellationToken ct )
    {
        var pdf = Session.Project.PdfContent;
        try
        {
            var png = await Renderer.GetAsync( page, ct );
            return await CreatePdfDisplayBitmapAsync( png, State.PdfView.NightColors, Current, ct );
        }
        catch ( Exception error ) when ( error is not OperationCanceledException )
        {
            if ( Current() )
            {
                ReportFailure( error, ControlsText.Format( PdfEvidenceText.PdfPageRenderFailed, page, FailureReason.Of( error ) ) );
            }

            return null;
        }

        bool Current() => !ct.IsCancellationRequested && !host.Closed && !_retired && pdf == Session.Project.PdfContent;
    }

    /// <summary>The reader scrolled another page under the reading line: it becomes the shown page and leads locked synchronization.</summary>
    private void ShowContinuousPdfPage( int page )
    {
        if ( page == Session.Project.PdfPage || _restoring.Suppressed )
            return;
        Session.ShowPdfPage( page );
        Session.Touch();
        ForgetWordBeside( page );
        State.PdfView.Page = page;
        _livePdfPageInput?.Value = page;

        host.QueuePositionStatus();
        host.UpdateSelectedChangeDetails();
        if ( State is { ThreeWay: true, Mode: WorkMode.Compare } )
        {
            host.PdfNavigationChanged();
        }
    }

    /// <summary>Moves the continuous column to the shown page, as rendering one page does in the single-page view.</summary>
    private void ShowShownPageContinuously( PdfContinuousView view, int page )
    {
        using ( _restoring.Enter() )
        {
            var fraction = State.PdfView.Page == page ? State.PdfView.ViewportY : 0;
            State.PdfView.Page = page;
            ForgetWordBeside( page );
            view.ScrollToPage( page, fraction );
            _livePdfPageInput?.Value = page;
        }

        host.QueuePositionStatus();
        host.UpdateSelectedChangeDetails();
    }

    /// <summary>
    /// Glides the continuous column to the page synchronization shows, which becomes the shown page at once; the glide stops
    /// where it is when <paramref name="operation"/> is cancelled.
    /// </summary>
    public Task MoveContinuousPdfAsync( PdfContinuousView view, int page, CancellationToken operation )
    {
        State.PdfView.Page = page;
        State.PdfView.ViewportY = 0;
        ForgetWordBeside( page );
        view.ShowPage( page );
        _livePdfPageInput?.Value = page;

        host.QueuePositionStatus();
        host.UpdateSelectedChangeDetails();
        var viewport = view.Viewport;
        return host.Scroll.MoveAsync( viewport,
            () => viewport.Offset.Y,
            view.MoveTo,
            () => ReferenceEquals( Continuous, view ) ? view.OffsetOf( page ) : null,
            () => viewport.Viewport.Height,
            operation );
    }

    private void ApplyContinuousPdfZoom( PdfContinuousView view )
    {
        var state = State.PdfView;
        if ( state.FitWidth || state.FitPage )
        {
            state.Zoom = PdfZoom.Fit( state.FitPage, view.Viewport.Bounds.Size, view.PageSize( view.CurrentPage ),
                StudioLayout.Number( "PdfViewport.MinimumFit" ), StudioLayout.Number( "PdfViewport.FitInset" ) );
        }

        view.SetZoom( state.Zoom );
        UpdatePdfAppearanceControls();
        host.UpdateZoomStatus();
    }

    private void CaptureContinuousPdfReading( PdfContinuousView view )
    {
        var state = State.PdfView;
        state.Page = view.CurrentPage;
        state.ViewportY = view.FractionInPage;
        state.ViewportX = view.Viewport.Extent.Width > 0 ? Math.Clamp( view.Viewport.Offset.X / view.Viewport.Extent.Width, 0, 1 ) : 0;
    }

    private async Task TogglePdfContinuousAsync()
    {
        CapturePdfReading();
        State.PdfView.Continuous = !State.PdfView.Continuous;
        Session.Touch();
        await host.RefreshAfterDraftEditAsync();
        if ( !State.PdfView.Continuous )
        {
            await RenderLivePdfAsync();
        }

        UpdatePdfContinuousControls();
        host.ShowStatus( State.PdfView.Continuous ? PdfEvidenceText.PdfContinuousShown : PdfEvidenceText.PdfSinglePageShown );
    }

    private void UpdatePdfContinuousControls()
    {
        foreach ( var control in host.Commands.GetValueOrDefault( "pdf-continuous" ) ?? [] )
        {
            control.Classes.Set( StudioClasses.Selected, State.PdfView.Continuous );
            if ( control is MenuItem item )
            {
                item.IsChecked = State.PdfView.Continuous;
            }
        }
    }
}
