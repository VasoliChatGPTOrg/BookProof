using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media.Imaging;
using Vipl.BookProof.BookModel.Localization;

namespace Vipl.BookProof.PdfEvidence;

/// <summary>
/// Owns the scan of one workspace: its rendered pages and text, the single-page and continuous surfaces with the inspector and
/// alignment panels, page switches, raster publication and viewport state. A scan that arrives without its measured pages goes
/// through <paramref name="prepare"/> first.
/// </summary>
public sealed partial class PdfPagePresenter( IPdfPageHost host, INameScope names, PdfPageCache pages,
    Func<ImmutableArray<byte>, CancellationToken, Task<PdfSourceInfo>> prepare ) : IDisposable
{
    // Session: reset by Clear.
    private readonly LatestOperation _pdfDisplayOperation = new();
    private readonly WorkerSlots _displayGate = new( 1 );
    private readonly SuppressionScope _restoring = new();
    private bool _retired;

    private EditingSession Session => host.Session;

    private WorkspaceState State => Session.Workspace;

    /// <summary>What the loaded scan is, its displayed page and that page's raster.</summary>
    public LivePdfScan Scan { get; } = new();

    /// <summary>Renders the scan's pages and keeps the latest ones; a successor window continues with the same cache.</summary>
    public PdfPageCache Renderer { get; set; } = pages;

    /// <summary>The scan's text; once it is read, the next synchronization maps the scan's pages to the books by it.</summary>
    public ScanTextLayer TextLayer => field ??= new( pdf => !host.Closed && pdf == Session.Project.PdfContent, host.ScanTextRead, ReportFailure );

    private ScrollViewer? _livePdfViewport;
    private NumericUpDown? _livePdfPageInput;

    private TextBlock? _livePdfRenderStatus;
    private Button? _livePdfRetry;

    private Image? DisplayedImage { get; set; }

    private TextBlock? ZoomLabel { get; set; }

    /// <summary>The scan's pages in one scrolling column, while the PDF view is continuous.</summary>
    public PdfContinuousView? Continuous { get; private set; }

    /// <summary>Forgets the controls of a layout without a scan column.</summary>
    public void Detach()
    {
        DisplayedImage = null;
        _livePdfPageInput = null;
        _livePdfViewport = null;
        ZoomLabel = null;
        _livePdfRenderStatus = null;
        _livePdfRetry = null;
    }

    public void Dispose()
    {
        Continuous?.Dispose();
        Continuous = null;
        Detach();
        TextLayer.Dispose();
        _pdfDisplayOperation.Dispose();
        _displayGate.Dispose();
        Scan.Dispose();
    }

    private void ReportFailure( Exception failure, string? message = null ) => host.ReportFailure( failure, PdfEvidenceText.PDFSource, message );

    public Control LivePdfPane()
    {
        if ( Session.Project.PdfContent.IsDefault )
        {
            return host.EmptyPane( PdfEvidenceText.NoPDFLoaded2,
                PdfEvidenceText.OpenTheOriginalScannedPDFToCompareAllThree, host.Command( "open-pdf", PdfEvidenceText.OpenPDF, "pdf-source" ) );
        }

        var grid = new Grid
        {
            RowDefinitions = new( "Auto,*" )
        };
        grid.Children.Add( LivePdfToolbar() );
        var continuous = State.PdfView.Continuous && Scan.PageCount > 0;
        Place( grid, continuous ? LivePdfContinuous() : LivePdfViewport( LivePdfImage() ), 1 );
        Place( grid, LivePdfRenderStatus(), 1 );
        UpdatePdfRenderStatus();
        var pane = host.ScanPane( Session.Project.PdfName, grid );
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
        ZoomLabel = Text( ControlsText.FitWidth, StudioClasses.Muted );
        foreach ( var control in new Control[]
        {
            PdfIconButton( "pdf-previous", PdfEvidenceText.PreviousPDFPage, "previous" ),
            _livePdfPageInput,
            Text( ControlsText.Format( PdfEvidenceText.PdfPageCount, Scan.PageCount ), StudioClasses.Muted ),
            PdfIconButton( "pdf-next", PdfEvidenceText.NextPDFPage, "next" ),
            PdfIconButton( "pdf-fit", ControlsText.FitWidth, "fit-width" ),
            PdfIconButton( "pdf-fit-page", PdfEvidenceText.FitPDFPage, "pages" ),
            PdfIconButton( "pdf-continuous", PdfEvidenceText.ContinuousPdfView, "continuous" ),
            PdfIconButton( "pdf-zoom-out", PdfEvidenceText.ZoomOutPDF, "zoom-out" ),
            PdfIconButton( "pdf-zoom-in", PdfEvidenceText.ZoomInPDF, "zoom-in" ),
            ZoomLabel
        } )
        {
            toolbar.Children.Add( control );
        }
        return toolbar;
    }

    private Button PdfIconButton( string id, string label, string icon )
    {
        var button = host.Command( id, label, icon );
        button.Content = Glyph( icon );
        button.Classes.Add( StudioClasses.PdfIconCommand );
        return button;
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
            IsVisible = Scan is { Rendering: false, CanRetry: false }
        };
        image.Bind( PdfReferenceImage.RegionBrushProperty, image.GetResourceObservable( "Studio.Accent" ) );
        var regionMenu = new ContextMenu();
        foreach ( var ( id, label ) in new[]
        {
            ( "pdf-reference-region", PdfEvidenceText.SetReferenceRectangleEllipsis ),
            ( "pdf-clear-region", PdfEvidenceText.ClearReferenceRectangle )
        } )
        {
            regionMenu.Items.Add( host.CommandItem( id, label ) );
        }
        regionMenu.Items.Add( new Separator() );
        regionMenu.Items.Add( host.CommandItem( "pdf-night-colors", PdfEvidenceText.PdfNightColors, true ) );
        image.ContextMenu = regionMenu;
        DisplayedImage = image;
        UpdatePdfReferenceRegion();
        UpdatePdfAppearanceControls();
        return image;
    }

    private ScrollViewer LivePdfViewport( PdfReferenceImage image )
    {
        var scroll = new ScrollViewer
        {
            FlowDirection = FlowDirection.LeftToRight,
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
        _livePdfRetry = host.Command( "pdf-retry", PdfEvidenceText.RetryPage, "redo" );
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
            ActivatePdfSource();
        }, RoutingStrategies.Bubble, true );
        pane.AddHandler( InputElement.PointerWheelChangedEvent, ( _, _ ) =>
        {
            host.CancelChangeNavigation();
            ActivatePdfSource();
        }, RoutingStrategies.Tunnel, true );
        pane.AddHandler( InputElement.TappedEvent, ( _, e ) => ChooseWord( e ), RoutingStrategies.Bubble, true );
        pane.GotFocus += ( _, _ ) =>
        {
            if ( host is { Rendering: false, Restoring.Suppressed: false, Synchronizing: false } )
            {
                ActivatePdfSource();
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
        if ( Continuous is { } continuous )
        {
            ShowShownPageContinuously( continuous, page );
            return;
        }

        using var display = _pdfDisplayOperation.Begin();
        var token = display.Token;
        using var report = host.BeginRender( CancelPage );
        var night = State.PdfView.NightColors;
        MoveLivePdfToPage( page );
        Scan.BeginRender();
        UpdatePdfRenderStatus();
        try
        {
            var png = await Renderer.GetAsync( page, token );
            if ( !Current() )
                return;
            var image = await CreatePdfDisplayBitmapAsync( png, night, Current, token );
            if ( image is null )
                return;
            if ( !Current() )
            {
                image.Dispose();
                return;
            }
            ShowLivePdfPage( page, image );
        }
        catch ( OperationCanceledException ) when ( !Current() || host.Closed )
        {
        }
        catch ( Exception ex ) when ( ex is not OperationCanceledException )
        {
            if ( !Current() )
                return;
            Scan.StopRender( ControlsText.Format( PdfEvidenceText.PdfPageRenderFailed, page, FailureReason.Of( ex ) ) );
            UpdatePdfRenderStatus();
            throw;
        }

        return;

        void CancelPage()
        {
            if ( !Current() || !Scan.Rendering )
                return;
            Scan.StopRender();
            _pdfDisplayOperation.Cancel();
            UpdatePdfRenderStatus();
        }

        bool Current() => !token.IsCancellationRequested && !_retired && bytes == Session.Project.PdfContent;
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
        using var slot = await _displayGate.EnterAsync( ct );
        if ( !current() )
            return null;
        return await Task.Run( () => PdfDisplayBitmap.Create( png, night ), ct );
    }

    /// <summary>Swaps the displayed scan, releases the previous raster and restores the PDF reading position on the new page.</summary>
    private void ShowLivePdfPage( int page, Bitmap image )
    {
        using ( _restoring.Enter() )
        {
            var old = Scan.Show( page, image );
            DisplayedImage?.Source = image;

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
        if ( State.PdfFocused )
        {
            host.UpdateDocumentStatus();
        }
    }

    private void UpdatePdfRenderStatus()
    {
        UpdatePdfInspector();
        DisplayedImage?.IsVisible = Scan is { Rendering: false, CanRetry: false };

        _livePdfRetry?.IsVisible = Scan.CanRetry;

        if ( _livePdfRenderStatus is null )
            return;
        _livePdfRenderStatus.Text = Scan.Rendering ? ControlsText.Format( PdfEvidenceText.RenderingPDFPage, Session.Project.PdfPage ) : Scan.RenderError;
        _livePdfRenderStatus.IsVisible = Scan.Rendering || Scan.RenderError is not null;
        AutomationProperties.SetName( _livePdfRenderStatus, _livePdfRenderStatus.Text ?? "" );
    }

    private void ApplyLivePdfZoom()
    {
        if ( Continuous is { } continuous )
        {
            ApplyContinuousPdfZoom( continuous );
            return;
        }

        if ( DisplayedImage is null || Scan.Raster is null )
            return;
        var view = State.PdfView;
        if ( view.FitWidth || view.FitPage )
        {
            var viewport = new Size( _livePdfViewport?.Bounds.Width ?? StudioLayout.Number( "PdfViewport.FallbackWidth" ), _livePdfViewport?.Bounds.Height ?? StudioLayout.Number( "PdfViewport.FallbackHeight" ) );
            view.Zoom = PdfZoom.Fit( view.FitPage, viewport, Scan.Raster.Size, StudioLayout.Number( "PdfViewport.MinimumFit" ), StudioLayout.Number( "PdfViewport.FitInset" ) );
        }

        DisplayedImage.Width = Scan.Raster.Size.Width * view.Zoom;
        DisplayedImage.Height = Scan.Raster.Size.Height * view.Zoom;
        UpdatePdfAppearanceControls();
        host.UpdateZoomStatus();
    }

    private Task MoveLivePdfAsync( int delta ) =>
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
            ReportFailure( error );
        }
    }

    /// <summary>Applies the common status bar command without losing the scan's reading position.</summary>
    public void ZoomAtReadingPosition( double zoom )
    {
        SetManualPdfZoom( zoom );
        RestorePdfReading();
    }

    private void SetManualPdfZoom( double zoom )
    {
        var view = State.PdfView;
        view.FitWidth = view.FitPage = false;
        view.Zoom = PdfViewState.NormalizeZoom( zoom );
        ApplyLivePdfZoom();
    }

    public void CapturePdfReading()
    {
        if ( Continuous is { } continuous )
        {
            if ( host is { Rendering: false, Restoring.Suppressed: false } && !_restoring.Suppressed )
            {
                CaptureContinuousPdfReading( continuous );
            }

            return;
        }

        if ( host.Rendering || host.Restoring.Suppressed || _restoring.Suppressed || Scan.Rendering || Scan.CanRetry || _livePdfViewport is null || DisplayedImage is null || !double.IsFinite( DisplayedImage.Width ) || !double.IsFinite( DisplayedImage.Height ) || DisplayedImage.Width <= 0 || DisplayedImage.Height <= 0 )
            return;
        var view = State.PdfView;
        view.Page = Session.Project.PdfPage;
        view.ViewportX = Math.Clamp( _livePdfViewport.Offset.X / DisplayedImage.Width, 0, 1 );
        view.ViewportY = Math.Clamp( _livePdfViewport.Offset.Y / DisplayedImage.Height, 0, 1 );
    }

    public void RestorePdfReading()
    {
        if ( Continuous is { } continuous )
        {
            continuous.ScrollToPage( Session.Project.PdfPage, State.PdfView.Page == Session.Project.PdfPage ? State.PdfView.ViewportY : 0 );
            return;
        }

        if ( _livePdfViewport is not null && DisplayedImage is not null && double.IsFinite( DisplayedImage.Width ) && double.IsFinite( DisplayedImage.Height ) && State.PdfView.Page == Session.Project.PdfPage )
        {
            _livePdfViewport.Offset = new( State.PdfView.ViewportX * Math.Max( 0, DisplayedImage.Width ), State.PdfView.ViewportY * Math.Max( 0, DisplayedImage.Height ) );
        }
    }
}
