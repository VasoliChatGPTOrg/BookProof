using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media.Imaging;

namespace Vipl.BookProof.PdfEvidence;

/// <summary>Owns the single-page and continuous scan surfaces, page switches, raster publication and viewport state.</summary>
public sealed partial class PdfPagePresenter( IPdfPageHost host ) : IDisposable
{
    private EditingSession Session => host.Session;

    private WorkspaceState State => Session.Workspace;

    private LivePdfScan Scan => host.Scan;

    private PdfPageCache PdfRenderer => host.PdfRenderer;

    private Image? _livePdfImage;
    private ScrollViewer? _livePdfViewport;
    private NumericUpDown? _livePdfPageInput;
    private TextBlock? _livePdfZoomLabel;

    private TextBlock? _livePdfRenderStatus;
    private Button? _livePdfRetry;

    public Image? DisplayedImage => _livePdfImage;

    public TextBlock? ZoomLabel => _livePdfZoomLabel;

    public PdfContinuousView? Continuous => _livePdfContinuous;

    /// <summary>Forgets the controls of a layout without a scan column.</summary>
    public void Detach()
    {
        _livePdfImage = null;
        _livePdfPageInput = null;
        _livePdfViewport = null;
        _livePdfZoomLabel = null;
        _livePdfRenderStatus = null;
        _livePdfRetry = null;
    }

    public void Dispose()
    {
        _livePdfContinuous?.Dispose();
        _livePdfContinuous = null;
        Detach();
    }

    public Control LivePdfPane()
    {
        if ( Session.Project.PdfContent.IsDefault )
        {
            return host.EmptyPane( PdfEvidenceText.NoPDFLoaded2,
                PdfEvidenceText.OpenTheOriginalScannedPDFToCompareAllThree, host.Cmd( "open-pdf", host.OpenTitle, "pdf-source" ) );
        }

        var grid = new Grid
        {
            RowDefinitions = new( "Auto,*" )
        };
        grid.Children.Add( LivePdfToolbar() );
        var continuous = State.PdfView.Continuous && Scan.PageCount > 0 && Scan.PageSizes.Count == Scan.PageCount;
        Place( grid, continuous ? LivePdfContinuous() : LivePdfViewport( LivePdfImage() ), 1 );
        Place( grid, LivePdfRenderStatus(), 1 );
        UpdatePdfRenderStatus();
        var pane = host.ScanPane( Session.Project.PdfName ?? host.PdfTitle, grid );
        ActivateOnPdfInput( pane );
        return pane;
    }

    /// <summary>Page navigation, fit and zoom commands with the page input and zoom label the window updates.</summary>
    private WrapPanel LivePdfToolbar()
    {
        var toolbar = new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            Classes = { StudioClasses.PdfToolbar, StudioClasses.PdfActions }
        };
        var pageInput = _livePdfPageInput = new NumericUpDown
        {
            Minimum = 1,
            Maximum = Math.Max( 1, Scan.PageCount ),
            Value = Session.Project.PdfPage,
            Classes = { StudioClasses.PdfPageInput },
            ShowButtonSpinner = false
        };
        AutomationProperties.SetName( _livePdfPageInput, PdfEvidenceText.PDFPage );
        pageInput.ValueChanged += ( _, _ ) => host.Events.Start( async () =>
        {
            if ( ReferenceEquals( _livePdfPageInput, pageInput ) )
            {
                await SetLivePdfPageAsync( ( int ) ( pageInput.Value ?? 1 ), synchronize: true );
            }
        } );
        _livePdfZoomLabel = Text( PdfEvidenceText.FitWidth, StudioClasses.Muted );
        foreach ( var control in new Control[]
        {
            host.PdfIconButton( "pdf-previous", PdfEvidenceText.PreviousPDFPage, "previous" ),
            _livePdfPageInput,
            Text( ControlsText.Format( PdfEvidenceText.PdfPageCount, Scan.PageCount ), StudioClasses.Muted ),
            host.PdfIconButton( "pdf-next", PdfEvidenceText.NextPDFPage, "next" ),
            host.PdfIconButton( "pdf-fit", PdfEvidenceText.FitWidth, "fit-width" ),
            host.PdfIconButton( "pdf-fit-page", PdfEvidenceText.FitPDFPage, "pages" ),
            host.PdfIconButton( "pdf-continuous", PdfEvidenceText.ContinuousPdfView, "continuous" ),
            host.PdfIconButton( "pdf-zoom-out", PdfEvidenceText.ZoomOutPDF, "zoom-out" ),
            host.PdfIconButton( "pdf-zoom-in", PdfEvidenceText.ZoomInPDF, "zoom-in" ),
            _livePdfZoomLabel
        } )
        {
            toolbar.Children.Add( control );
        }
        return toolbar;
    }

    /// <summary>The page raster with its reference-rectangle and night-color context menu.</summary>
    private PdfReferenceImage LivePdfImage()
    {
        var image = new PdfReferenceImage
        {
            Source = Scan.Raster,
            Stretch = Stretch.Uniform,
            VerticalAlignment = VerticalAlignment.Top,
            HorizontalAlignment = HorizontalAlignment.Center,
            Classes = { StudioClasses.PdfImage },
            IsVisible = Scan is { Rendering: false, RenderError: null }
        };
        image.Bind( PdfReferenceImage.RegionBrushProperty, host.Theme.GetResourceObservable( "Studio.Accent" ) );
        var regionMenu = new ContextMenu();
        foreach ( var ( id, label ) in new[]
        {
            ( "pdf-reference-region", PdfEvidenceText.SetReferenceRectangleEllipsis ),
            ( "pdf-clear-region", PdfEvidenceText.ClearReferenceRectangle )
        } )
        {
            regionMenu.Items.Add( host.PdfMenuItem( id, label ) );
        }
        regionMenu.Items.Add( new Separator() );
        regionMenu.Items.Add( host.PdfMenuItem( "pdf-night-colors", PdfEvidenceText.PdfNightColors, true ) );
        image.ContextMenu = regionMenu;
        _livePdfImage = image;
        UpdatePdfReferenceRegion();
        UpdatePdfAppearanceControls();
        return image;
    }

    private ScrollViewer LivePdfViewport( PdfReferenceImage image )
    {
        var scroll = new ScrollViewer
        {
            Content = image,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        _livePdfViewport = scroll;
        scroll.SizeChanged += ( _, _ ) => ApplyLivePdfZoom();
        scroll.ScrollChanged += ( _, _ ) => CapturePdfReading();
        return scroll;
    }

    /// <summary>Rendering and failure text with a page-specific retry over the viewport.</summary>
    private StackPanel LivePdfRenderStatus()
    {
        _livePdfRenderStatus = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap
        };
        _livePdfRetry = host.Cmd( "pdf-retry", PdfEvidenceText.RetryPage, "redo" );
        _livePdfRetry.HorizontalAlignment = HorizontalAlignment.Left;
        return new StackPanel
        {
            Classes = { StudioClasses.PdfRenderStatus },
            VerticalAlignment = VerticalAlignment.Top,
            Children = { _livePdfRenderStatus, _livePdfRetry }
        };
    }

    /// <summary>Pointer, wheel and focus input inside the scan make the PDF the active source.</summary>
    private void ActivateOnPdfInput( Control pane )
    {
        pane.Tag = "pdf-reference";
        pane.AddHandler( InputElement.PointerPressedEvent, ( _, _ ) =>
        {
            host.CancelChangeNavigation();
            host.ActivatePdfSource();
        }, RoutingStrategies.Bubble, true );
        pane.AddHandler( InputElement.PointerWheelChangedEvent, ( _, _ ) =>
        {
            host.CancelChangeNavigation();
            host.ActivatePdfSource();
        }, RoutingStrategies.Tunnel, true );
        pane.GotFocus += ( _, _ ) =>
        {
            if ( !host.Rendering && !host.RestoringLocations && !host.Synchronizing )
            {
                host.ActivatePdfSource();
            }
        };
    }

    public Task PdfRenderTask { get; private set; } = Task.CompletedTask;

    public Task RenderLivePdfAsync() => PdfRenderTask = RenderLivePdfCoreAsync();

    private async Task RenderLivePdfCoreAsync()
    {
        var bytes = Session.Project.PdfContent;
        if ( bytes.IsDefault || Scan.PageCount == 0 )
            return;
        var page = Math.Clamp( Session.Project.PdfPage, 1, Scan.PageCount );
        if ( _livePdfContinuous is { } continuous )
        {
            ShowShownPageContinuously( continuous, page );
            return;
        }

        using var display = host.DisplayOperation.Begin();
        using var report = host.BeginRender( host.DisplayOperation.Cancel );
        var night = State.PdfView.NightColors;
        MoveLivePdfToPage( page );
        Scan.BeginRender();
        UpdatePdfRenderStatus();
        try
        {
            var png = await PdfRenderer.GetAsync( page );
            if ( !Current() )
                return;
            var image = await CreatePdfDisplayBitmapAsync( png, night, Current, display.Token );
            if ( image is null )
                return;
            if ( !Current() )
            {
                image.Dispose();
                return;
            }
            ShowLivePdfPage( page, image );
        }
        catch ( OperationCanceledException ) when ( !Current() || display.Token.IsCancellationRequested || host.Closed )
        {
        }
        catch ( Exception ex ) when ( ex is not OperationCanceledException )
        {
            if ( !Current() )
                return;
            Scan.FailRender( ControlsText.Format( PdfEvidenceText.PdfPageRenderFailed, page, ex.Message ) );
            UpdatePdfRenderStatus();
            throw;
        }

        return;

        bool Current() => display.IsCurrent && !host.Retired && bytes == Session.Project.PdfContent;
    }

    /// <summary>A different page starts at its top-left corner.</summary>
    private void MoveLivePdfToPage( int page )
    {
        if ( State.PdfView.Page == page )
            return;
        State.PdfView.Page = page;
        State.PdfView.ViewportX = State.PdfView.ViewportY = 0;
        _livePdfViewport?.Offset = default;
    }

    /// <summary>Prepares one display bitmap at a time; returns null when the render became stale while it waited.</summary>
    private async Task<Bitmap?> CreatePdfDisplayBitmapAsync( byte[] png, bool night, Func<bool> current, CancellationToken ct )
    {
        using var slot = await host.DisplayGate.EnterAsync( ct );
        if ( !current() )
            return null;
        return await Task.Run( () => PdfDisplayBitmap.Create( png, night ), ct );
    }

    /// <summary>Swaps the displayed scan, releases the previous raster and restores the PDF reading position on the new page.</summary>
    private void ShowLivePdfPage( int page, Bitmap image )
    {
        using ( host.RestoringPdf.Enter() )
        {
            var old = Scan.Show( page, image );
            _livePdfImage?.Source = image;

            UpdatePdfInspector();
            old?.Dispose();
            _livePdfPageInput?.Value = page;

            Scan.CompleteRender();
            UpdatePdfRenderStatus();
            ApplyLivePdfZoom();
            UpdateLivePdfControls();
            UpdatePdfReferenceRegion();
            host.UpdateLayout();
            RestorePdfReading();
            host.UpdateLayout();
        }
        host.QueuePositionStatus();
        host.UpdateSelectedChangeDetails();
        if ( host.PdfFocused )
        {
            host.UpdateDocumentStatus();
        }
    }

    private void UpdatePdfRenderStatus()
    {
        UpdatePdfInspector();
        _livePdfImage?.IsVisible = Scan is { Rendering: false, RenderError: null };

        _livePdfRetry?.IsVisible = Scan.RenderError is not null;

        if ( _livePdfRenderStatus is null )
            return;
        _livePdfRenderStatus.Text = Scan.Rendering ? ControlsText.Format( PdfEvidenceText.RenderingPDFPage, Session.Project.PdfPage ) : Scan.RenderError;
        _livePdfRenderStatus.IsVisible = Scan.Rendering || Scan.RenderError is not null;
        AutomationProperties.SetName( _livePdfRenderStatus, _livePdfRenderStatus.Text ?? "" );
    }

    public void ApplyLivePdfZoom()
    {
        if ( _livePdfContinuous is { } continuous )
        {
            ApplyContinuousPdfZoom( continuous );
            return;
        }

        if ( _livePdfImage is null || Scan.Raster is null )
            return;
        var view = State.PdfView;
        if ( view.FitWidth || view.FitPage )
        {
            var viewport = new Size( _livePdfViewport?.Bounds.Width ?? StudioLayout.Number( "PdfViewport.FallbackWidth" ), _livePdfViewport?.Bounds.Height ?? StudioLayout.Number( "PdfViewport.FallbackHeight" ) );
            view.Zoom = PdfZoom.Fit( view.FitPage, viewport, Scan.Raster.Size, StudioLayout.Number( "PdfViewport.MinimumFit" ), StudioLayout.Number( "PdfViewport.FitInset" ) );
        }

        _livePdfImage.Width = Scan.Raster.Size.Width * view.Zoom;
        _livePdfImage.Height = Scan.Raster.Size.Height * view.Zoom;
        UpdatePdfAppearanceControls();
        host.UpdateZoomStatus();
    }

    public Task MoveLivePdfAsync( int delta ) =>
        SetLivePdfPageAsync( Session.Project.PdfPage + delta, State is { ThreeWay: true, Mode: WorkMode.Compare } );

    public async Task SetLivePdfPageAsync( int requested, bool synchronize )
    {
        if ( Scan.PageCount == 0 )
            return;
        var page = Math.Clamp( requested, 1, Scan.PageCount );
        if ( page == Session.Project.PdfPage )
            return;
        Session.ShowPdfPage( page );
        Session.Touch();
        if ( synchronize )
        {
            host.PdfNavigationChanged();
        }

        try
        {
            await RenderLivePdfAsync();
        }
        catch ( Exception error )
        {
            host.ReportFailure( error );
        }
    }

    /// <summary>Applies the common status bar command without losing the scan's reading position.</summary>
    public void ZoomAtReadingPosition( double zoom )
    {
        SetManualPdfZoom( zoom );
        RestorePdfReading();
    }

    public void SetManualPdfZoom( double zoom )
    {
        var view = State.PdfView;
        view.FitWidth = view.FitPage = false;
        view.Zoom = PdfViewState.NormalizeZoom( zoom );
        ApplyLivePdfZoom();
    }

    public void CapturePdfReading()
    {
        if ( _livePdfContinuous is { } continuous )
        {
            if ( !host.Rendering && !host.RestoringLocations && !host.RestoringPdf.Suppressed )
            {
                CaptureContinuousPdfReading( continuous );
            }

            return;
        }

        if ( host.Rendering || host.RestoringLocations || host.RestoringPdf.Suppressed || Scan.Rendering || Scan.RenderError is not null || _livePdfViewport is null || _livePdfImage is null || !double.IsFinite( _livePdfImage.Width ) || !double.IsFinite( _livePdfImage.Height ) || _livePdfImage.Width <= 0 || _livePdfImage.Height <= 0 )
            return;
        var view = State.PdfView;
        view.Page = Session.Project.PdfPage;
        view.ViewportX = Math.Clamp( _livePdfViewport.Offset.X / _livePdfImage.Width, 0, 1 );
        view.ViewportY = Math.Clamp( _livePdfViewport.Offset.Y / _livePdfImage.Height, 0, 1 );
    }

    public void RestorePdfReading()
    {
        if ( _livePdfContinuous is { } continuous )
        {
            continuous.ScrollToPage( Session.Project.PdfPage, State.PdfView.Page == Session.Project.PdfPage ? State.PdfView.ViewportY : 0 );
            return;
        }

        if ( _livePdfViewport is not null && _livePdfImage is not null && double.IsFinite( _livePdfImage.Width ) && double.IsFinite( _livePdfImage.Height ) && State.PdfView.Page == Session.Project.PdfPage )
        {
            _livePdfViewport.Offset = new( State.PdfView.ViewportX * Math.Max( 0, _livePdfImage.Width ), State.PdfView.ViewportY * Math.Max( 0, _livePdfImage.Height ) );
        }
    }
}
