using Avalonia.Media.Imaging;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>The scan's pages in one scrolling column, while the PDF view is continuous.</summary>
    private PdfContinuousView? _livePdfContinuous;

    /// <summary>PDF page sizes are in points, 72 to the inch.</summary>
    private const double PdfPointsPerInch = 72;

    /// <summary>Each page's size at zoom 1, in the units of the rasters the page cache renders.</summary>
    private IReadOnlyList<Size> PdfPageSizes( ImmutableArray<byte> pdf )
    {
        var scale = Options.Pdf.PreviewDpi / PdfPointsPerInch;
        return [ .. PdfRasterizer.PageSizes( pdf.ToArray() ).Select( size => size * scale ) ];
    }

    private Control LivePdfContinuous()
    {
        _livePdfImage = null;
        _livePdfViewport = null;
        var view = _livePdfContinuous = new PdfContinuousView( _scan.PageSizes, StudioLayout.Number( "PdfContinuous.PageGap" ), RenderContinuousPdfPageAsync );
        Views.Register( () =>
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
        if ( page == Session.Project.PdfPage || _restoringPdf )
            return;
        Session.ShowPdfPage( page );
        Session.Touch();
        State.PdfView.Page = page;
        if ( _livePdfPageInput is not null )
        {
            _livePdfPageInput.Value = page;
        }

        QueuePositionStatus();
        UpdateSelectedChangeDetails();
        if ( State.ThreeWay && State.Mode == WorkMode.Compare )
        {
            PdfNavigationChanged();
        }
    }

    /// <summary>Moves the continuous column to the shown page, as rendering one page does in the single-page view.</summary>
    private void ShowShownPageContinuously( PdfContinuousView view, int page )
    {
        var restoring = _restoringPdf;
        _restoringPdf = true;
        try
        {
            var fraction = State.PdfView.Page == page ? State.PdfView.ViewportY : 0;
            State.PdfView.Page = page;
            view.ScrollToPage( page, fraction );
            if ( _livePdfPageInput is not null )
            {
                _livePdfPageInput.Value = page;
            }
        }
        finally
        {
            _restoringPdf = restoring;
        }

        QueuePositionStatus();
        UpdateSelectedChangeDetails();
    }

    /// <summary>
    /// Glides the continuous column to the page synchronization shows, which becomes the shown page at once; the glide stops
    /// where it is when <paramref name="operation"/> is cancelled.
    /// </summary>
    private Task MoveContinuousPdfAsync( PdfContinuousView view, int page, CancellationToken operation )
    {
        State.PdfView.Page = page;
        State.PdfView.ViewportY = 0;
        view.ShowPage( page );
        if ( _livePdfPageInput is not null )
        {
            _livePdfPageInput.Value = page;
        }

        QueuePositionStatus();
        UpdateSelectedChangeDetails();
        var viewport = view.Viewport;
        return _syncScroll.MoveAsync( viewport,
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
        UpdatePdfAppearanceControls();
        UpdateZoomStatus();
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
        await RefreshLiveAsync( false );
        if ( !State.PdfView.Continuous )
        {
            await RenderLivePdfAsync();
        }

        UpdatePdfContinuousControls();
        GlobalStatus.Text = State.PdfView.Continuous ? UiText.PdfContinuousShown : UiText.PdfSinglePageShown;
    }

    private void UpdatePdfContinuousControls()
    {
        foreach ( var control in Commands.GetValueOrDefault( "pdf-continuous" ) ?? [] )
        {
            control.Classes.Set( "selected", State.PdfView.Continuous );
            if ( control is MenuItem item )
            {
                item.IsChecked = State.PdfView.Continuous;
            }
        }
    }
}
