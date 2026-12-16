using Avalonia.Media.Imaging;

namespace Vipl.BookProof.PdfEvidence;

public sealed partial class PdfPagePresenter
{
    /// <summary>The scan's pages in one scrolling column, while the PDF view is continuous.</summary>
    private PdfContinuousView? _livePdfContinuous;

    /// <summary>PDF page sizes are in points, 72 to the inch.</summary>
    private const double PdfPointsPerInch = 72;

    /// <summary>Each page's size at zoom 1, in the units of the rasters the page cache renders.</summary>
    public IReadOnlyList<Size> PdfPageSizes( ImmutableArray<byte> pdf )
    {
        var scale = host.PreviewDpi / PdfPointsPerInch;
        return [ .. PdfRasterizer.PageSizes( [ .. pdf ] ).Select( size => size * scale ) ];
    }

    private ScrollViewer LivePdfContinuous()
    {
        _livePdfImage = null;
        _livePdfViewport = null;
        var view = _livePdfContinuous = new PdfContinuousView( Scan.PageSizes, StudioLayout.Number( "PdfContinuous.PageGap" ), RenderContinuousPdfPageAsync );
        host.RegisterCleanup( () =>
        {
            view.Dispose();
            if ( ReferenceEquals( _livePdfContinuous, view ) )
            {
                _livePdfContinuous = null;
            }
        } );
        view.Viewport.SizeChanged += ( _, _ ) => ApplyLivePdfZoom();
        view.Viewport.ScrollChanged += ( _, _ ) => CapturePdfReading();
        view.PageChanged += ShowContinuousPdfPage;
        view.ScrollToPage( Session.Project.PdfPage, State.PdfView.Page == Session.Project.PdfPage ? State.PdfView.ViewportY : 0 );
        return view.Viewport;
    }

    private async Task<Bitmap?> RenderContinuousPdfPageAsync( int page, CancellationToken ct )
    {
        var pdf = Session.Project.PdfContent;
        var png = await PdfRenderer.GetAsync( page ).WaitAsync( ct );
        return await CreatePdfDisplayBitmapAsync( png, State.PdfView.NightColors, () => !ct.IsCancellationRequested && pdf == Session.Project.PdfContent, ct );
    }

    /// <summary>The reader scrolled another page under the reading line: it becomes the shown page and leads locked synchronization.</summary>
    private void ShowContinuousPdfPage( int page )
    {
        if ( page == Session.Project.PdfPage || host.RestoringPdf.Suppressed )
            return;
        Session.ShowPdfPage( page );
        Session.Touch();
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
        using ( host.RestoringPdf.Enter() )
        {
            var fraction = State.PdfView.Page == page ? State.PdfView.ViewportY : 0;
            State.PdfView.Page = page;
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
        view.ShowPage( page );
        _livePdfPageInput?.Value = page;

        host.QueuePositionStatus();
        host.UpdateSelectedChangeDetails();
        var viewport = view.Viewport;
        return host.Scroll.MoveAsync( viewport,
            () => viewport.Offset.Y,
            view.MoveTo,
            () => ReferenceEquals( _livePdfContinuous, view ) ? view.OffsetOf( page ) : null,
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
        host.UpdatePdfAppearanceControls();
        host.UpdateZoomStatus();
    }

    private void CaptureContinuousPdfReading( PdfContinuousView view )
    {
        var state = State.PdfView;
        state.Page = view.CurrentPage;
        state.ViewportY = view.FractionInPage;
        state.ViewportX = view.Viewport.Extent.Width > 0 ? Math.Clamp( view.Viewport.Offset.X / view.Viewport.Extent.Width, 0, 1 ) : 0;
    }

    public async Task TogglePdfContinuousAsync()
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

    public void UpdatePdfContinuousControls()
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
