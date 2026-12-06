using Avalonia.Layout;
using Avalonia.Media.Imaging;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly LivePdfScan _scan = new();
    private Image? _livePdfImage;
    private ScrollViewer? _livePdfViewport;
    private NumericUpDown? _livePdfPageInput;
    private TextBlock? _livePdfZoomLabel;

    internal PdfPageCache PdfRenderer { get; set; }

    private TextBlock? _livePdfRenderStatus;
    private Button? _livePdfRetry;
    private readonly LatestOperation _pdfDisplayOperation = new();
    private bool _pdfRetired;
    private readonly SuppressionScope _restoringPdf = new();

    private bool PdfFocused
    {
        get => State.PdfFocused;
        set => State.PdfFocused = value;
    }

    internal int LivePdfCount => _scan.PageCount;

    internal Task LoadLivePdfAsync( byte[] bytes, string name, bool markDirty = true, string? sourcePath = null )
        => LoadLivePdfContentAsync( [ .. bytes ], name, markDirty: markDirty, sourcePath: sourcePath );

    private async Task LoadLivePdfContentAsync( ImmutableArray<byte> bytes, string name, bool preserveMapping = false, bool markDirty = true, string? sourcePath = null, PdfSourceInfo? prepared = null )
    {
        if ( FileWriteInProgress )
        {
            throw new BookOperationRefusedException( UiText.WaitForTheFileWriteBeforeReplacingTheSource );
        }

        var ( count, identity ) = prepared ?? await _files.PreparePdfAsync( bytes, default ).ConfigureAwait(false);
        var pageSizes = await Task.Run( () => PdfPageSizes( bytes ) ).ConfigureAwait(false);
        if ( _pdfRetired )
            return;
        var replaced = !Session.Project.PdfContent.IsDefault && !preserveMapping;
        if ( !preserveMapping )
        {
            CaptureWorkspaceReading();
        }

        _pdfDisplayOperation.Cancel();
        PdfRenderer.Bind( bytes );
        _scan.Bind( count, identity, sourcePath, pageSizes );
        if ( !preserveMapping )
        {
            State.PdfView = new();
        }

        Session.ReplacePdf( bytes, name, count, preserveMapping, markDirty );
        // The read keeps its text layer only for the scan the session holds, and a short read can finish before its
        // continuation is awaited, so it starts once the session holds these bytes.
        ReadPdfText( bytes );

        using ( _restoringPdf.Enter() )
        {
            await RenderLivePdfAsync().ConfigureAwait(false);
            if ( !_pdfRetired && ( bytes == Session.Project.PdfContent ) )
            {
                await RefreshLiveAsync( false ).ConfigureAwait(false);
            }
        }
        if ( replaced )
        {
            GlobalStatus.Text = UiText.PDFReplacedCalibrationResetForTheNewScan;
        }
    }

    private Control LivePdfPane()
    {
        if ( Session.Project.PdfContent.IsDefault )
        {
            return SourcePane( SourcePaneKind.Pdf, PdfSourceCaption, UiText.NoPDFLoaded2,
                SourcePlaceholder( UiText.OpenTheOriginalScannedPDFToCompareAllThree, Cmd( "open-pdf", UiText.OpenPDF, "pdf-source" ) ) );
        }

        var grid = new Grid
        {
            RowDefinitions = new( "Auto,*" )
        };
        grid.Children.Add( LivePdfToolbar() );
        var continuous = State.PdfView.Continuous && _scan.PageCount > 0 && _scan.PageSizes.Count == _scan.PageCount;
        Place( grid, continuous ? LivePdfContinuous() : LivePdfViewport( LivePdfImage() ), 1 );
        Place( grid, LivePdfRenderStatus(), 1 );
        UpdatePdfRenderStatus();
        var pane = SourcePane( SourcePaneKind.Pdf, PdfSourceCaption, Session.Project.PdfName ?? UiText.PDF, grid, role: UiText.ReadOnly );
        ActivateOnPdfInput( pane );
        return pane;
    }

    /// <summary>Page navigation, fit and zoom commands with the page input and zoom label the window updates.</summary>
    private WrapPanel LivePdfToolbar()
    {
        var toolbar = new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            Classes = { "studio-pdf-toolbar", "studio-pdf-actions" }
        };
        var pageInput = _livePdfPageInput = new NumericUpDown
        {
            Minimum = 1,
            Maximum = Math.Max( 1, _scan.PageCount ),
            Value = Session.Project.PdfPage,
            Classes = { "studio-pdf-page-input" },
            ShowButtonSpinner = false
        };
        Avalonia.Automation.AutomationProperties.SetName( _livePdfPageInput, UiText.PDFPage );
        pageInput.ValueChanged += ( _, _ ) => Events.Start( async () =>
        {
            if ( ReferenceEquals( _livePdfPageInput, pageInput ) )
            {
                await SetLivePdfPageAsync( ( int ) ( pageInput.Value ?? 1 ), synchronize: true ).ConfigureAwait(false);
            }
        } );
        _livePdfZoomLabel = Text( UiText.FitWidth, "muted" );
        foreach ( var control in new Control[]
        {
            PdfIconButton( "pdf-previous", UiText.PreviousPDFPage, "previous" ),
            _livePdfPageInput,
            Text( UiText.Format( UiText.PdfPageCount, _scan.PageCount ), "muted" ),
            PdfIconButton( "pdf-next", UiText.NextPDFPage, "next" ),
            PdfIconButton( "pdf-fit", UiText.FitWidth, "fit-width" ),
            PdfIconButton( "pdf-fit-page", UiText.FitPDFPage, "pages" ),
            PdfIconButton( "pdf-continuous", UiText.ContinuousPdfView, "continuous" ),
            PdfIconButton( "pdf-zoom-out", UiText.ZoomOutPDF, "zoom-out" ),
            PdfIconButton( "pdf-zoom-in", UiText.ZoomInPDF, "zoom-in" ),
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
            Source = _scan.Raster,
            Stretch = Stretch.Uniform,
            VerticalAlignment = VerticalAlignment.Top,
            HorizontalAlignment = HorizontalAlignment.Center,
            Classes = { "studio-pdf-image" },
            IsVisible = _scan is { Rendering: false, RenderError: null }
        };
        image.Bind( PdfReferenceImage.RegionBrushProperty, this.GetResourceObservable( "Studio.Accent" ) );
        var regionMenu = new ContextMenu();
        foreach ( var ( id, label ) in new[]
        {
            ( "pdf-reference-region", UiText.SetReferenceRectangleEllipsis ),
            ( "pdf-clear-region", UiText.ClearReferenceRectangle )
        } )
        {
            regionMenu.Items.Add( PdfMenuItem( id, label ) );
        }
        regionMenu.Items.Add( new Separator() );
        regionMenu.Items.Add( PdfMenuItem( "pdf-night-colors", UiText.PdfNightColors, true ) );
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
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto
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
        _livePdfRetry = Cmd( "pdf-retry", UiText.RetryPage, "redo" );
        _livePdfRetry.HorizontalAlignment = HorizontalAlignment.Left;
        return new StackPanel
        {
            Classes = { "studio-pdf-render-status" },
            VerticalAlignment = VerticalAlignment.Top,
            Children = { _livePdfRenderStatus, _livePdfRetry }
        };
    }

    /// <summary>Pointer, wheel and focus input inside the scan make the PDF the active source.</summary>
    private void ActivateOnPdfInput( Control pane )
    {
        pane.Tag = "pdf-reference";
        pane.AddHandler( PointerPressedEvent, ( _, _ ) =>
        {
            CancelChangeNavigation();
            ActivatePdfSource();
        }, Avalonia.Interactivity.RoutingStrategies.Bubble, true );
        pane.AddHandler( PointerWheelChangedEvent, ( _, _ ) =>
        {
            CancelChangeNavigation();
            ActivatePdfSource();
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel, true );
        pane.GotFocus += ( _, _ ) =>
        {
            if ( !_rendering.Suppressed && !_restoringLocations.Suppressed && !_synchronizing.Suppressed )
            {
                ActivatePdfSource();
            }
        };
    }

    private Button PdfIconButton( string id, string label, string icon ) => IconCommand( id, label, icon, "studio-pdf-icon-command" );

    internal void ActivatePdfSource()
    {
        // The reader takes the scan over from a synchronization that is still moving it.
        if ( _livePdfContinuous is { } continuous )
        {
            _syncScroll.Stop( continuous.Viewport );
        }

        if ( !PdfFocused )
        {
            CancelSynchronization();
        }

        PdfFocused = true;
        UpdateDocumentStatus();
        UpdateEditorContext();
        UpdateStyleInspector();
    }

    internal void ActivateBookSource( BookSide side, string path )
    {
        var book = Session.BookFor( side );
        if ( book is null )
            return;
        if ( PdfFocused || State.ActiveSide != side )
        {
            CancelSynchronization();
        }

        // The reader takes the pane over from a synchronization that is still moving it.
        if ( Views[ side ].DesignScroll is { } designScroll )
        {
            _syncScroll.Stop( designScroll );
        }

        ClearResourceInspection();
        if ( !WorkspaceState.IsTextResource( book, path ) )
        {
            path = State.ResourceFor( side, book ) ?? book.Documents[ 0 ].Path;
        }

        if ( book.FindDocument( path ) is null )
        {
            State.Scope = BookViewScope.CurrentHtml;
        }

        if ( side == BookSide.Original && State.Mode == WorkMode.Edit )
        {
            SetWorkMode( WorkMode.Compare );
        }

        PdfFocused = false;
        State.ActiveSide = side;
        State.ActivePath = path;
        State.ActiveResources[ side ] = path;
        var view = State.ViewFor( side, path );
        view.Editor = book.FindDocument( path ) is not null ? view.Editor ?? EditorView.Design : EditorView.Code;
        State.Editor = view.Editor.Value;
        UpdateDocumentStatus();
        UpdateEditorContext();
        UpdateStyleInspector();
    }

    internal Task PdfRenderTask { get; private set; } = Task.CompletedTask;

    private Task RenderLivePdfAsync() => PdfRenderTask = RenderLivePdfCoreAsync();

    private async Task RenderLivePdfCoreAsync()
    {
        var bytes = Session.Project.PdfContent;
        if ( bytes.IsDefault || _scan.PageCount == 0 )
            return;
        var page = Math.Clamp( Session.Project.PdfPage, 1, _scan.PageCount );
        if ( _livePdfContinuous is { } continuous )
        {
            ShowShownPageContinuously( continuous, page );
            return;
        }

        using var display = _pdfDisplayOperation.Begin();
        using var report = Work.Begin( WorkKind.RenderingPdf, UiText.WorkRenderingPdf, _pdfDisplayOperation.Cancel );
        var night = State.PdfView.NightColors;
        MoveLivePdfToPage( page );
        _scan.BeginRender();
        UpdatePdfRenderStatus();
        try
        {
            var png = await PdfRenderer.GetAsync( page ).ConfigureAwait(false);
            if ( !Current() )
                return;
            var image = await CreatePdfDisplayBitmapAsync( png, night, Current, display.Token ).ConfigureAwait(false);
            if ( image is null )
                return;
            if ( !Current() )
            {
                image.Dispose();
                return;
            }
            ShowLivePdfPage( page, image );
        }
        catch ( OperationCanceledException ) when ( !Current() || display.Token.IsCancellationRequested || _closed )
        {
        }
        catch ( Exception ex ) when ( ex is not OperationCanceledException )
        {
            if ( !Current() )
                return;
            _scan.FailRender( UiText.Format( UiText.PdfPageRenderFailed, page, ex.Message ) );
            UpdatePdfRenderStatus();
            throw;
        }

        return;

        bool Current() => display.IsCurrent && !_pdfRetired && bytes == Session.Project.PdfContent;
    }

    /// <summary>A different page starts at its top-left corner.</summary>
    private void MoveLivePdfToPage( int page )
    {
        if ( State.PdfView.Page == page )
            return;
        State.PdfView.Page = page;
        State.PdfView.ViewportX = State.PdfView.ViewportY = 0;
        if ( _livePdfViewport is not null )
        {
            _livePdfViewport.Offset = default;
        }
    }

    /// <summary>Prepares one display bitmap at a time; returns null when the render became stale while it waited.</summary>
    private async Task<Bitmap?> CreatePdfDisplayBitmapAsync( byte[] png, bool night, Func<bool> current, CancellationToken ct )
    {
        using var slot = await _pdfDisplayGate.EnterAsync( ct ).ConfigureAwait(false);
        if ( !current() )
            return null;
        return await Task.Run( () => PdfDisplayBitmap.Create( png, night ), ct ).ConfigureAwait(false);
    }

    /// <summary>Swaps the displayed scan, releases the previous raster and restores the PDF reading position on the new page.</summary>
    private void ShowLivePdfPage( int page, Bitmap image )
    {
        using ( _restoringPdf.Enter() )
        {
            var old = _scan.Show( page, image );
            if ( _livePdfImage is not null )
            {
                _livePdfImage.Source = image;
            }

            UpdatePdfInspector();
            old?.Dispose();
            if ( _livePdfPageInput is not null )
            {
                _livePdfPageInput.Value = page;
            }

            _scan.CompleteRender();
            UpdatePdfRenderStatus();
            ApplyLivePdfZoom();
            UpdateLivePdfControls();
            UpdatePdfReferenceRegion();
            UpdateLayout();
            RestorePdfReading();
            UpdateLayout();
        }
        QueuePositionStatus();
        UpdateSelectedChangeDetails();
        if ( PdfFocused )
        {
            UpdateDocumentStatus();
        }
    }

    private void UpdatePdfRenderStatus()
    {
        UpdatePdfInspector();
        if ( _livePdfImage is not null )
        {
            _livePdfImage.IsVisible = _scan is { Rendering: false, RenderError: null };
        }

        if ( _livePdfRetry is not null )
        {
            _livePdfRetry.IsVisible = _scan.RenderError is not null;
        }

        if ( _livePdfRenderStatus is null )
            return;
        _livePdfRenderStatus.Text = _scan.Rendering ? UiText.Format( UiText.RenderingPDFPage, Session.Project.PdfPage ) : _scan.RenderError;
        _livePdfRenderStatus.IsVisible = _scan.Rendering || _scan.RenderError is not null;
        Avalonia.Automation.AutomationProperties.SetName( _livePdfRenderStatus, _livePdfRenderStatus.Text ?? "" );
    }

    private void ApplyLivePdfZoom()
    {
        if ( _livePdfContinuous is { } continuous )
        {
            ApplyContinuousPdfZoom( continuous );
            return;
        }

        if ( _livePdfImage is null || _scan.Raster is null )
            return;
        var view = State.PdfView;
        if ( view.FitWidth || view.FitPage )
        {
            var viewport = new Size( _livePdfViewport?.Bounds.Width ?? StudioLayout.Number( "PdfViewport.FallbackWidth" ), _livePdfViewport?.Bounds.Height ?? StudioLayout.Number( "PdfViewport.FallbackHeight" ) );
            view.Zoom = PdfZoom.Fit( view.FitPage, viewport, _scan.Raster.Size, StudioLayout.Number( "PdfViewport.MinimumFit" ), StudioLayout.Number( "PdfViewport.FitInset" ) );
        }

        _livePdfImage.Width = _scan.Raster.Size.Width * view.Zoom;
        _livePdfImage.Height = _scan.Raster.Size.Height * view.Zoom;
        UpdatePdfAppearanceControls();
        UpdateZoomStatus();
    }

    private Task MoveLivePdfAsync( int delta ) =>
        SetLivePdfPageAsync( Session.Project.PdfPage + delta, State is { ThreeWay: true, Mode: WorkMode.Compare } );

    private async Task SetLivePdfPageAsync( int requested, bool synchronize )
    {
        if ( _scan.PageCount == 0 )
            return;
        var page = Math.Clamp( requested, 1, _scan.PageCount );
        if ( page == Session.Project.PdfPage )
            return;
        Session.ShowPdfPage( page );
        Session.Touch();
        if ( synchronize )
        {
            PdfNavigationChanged();
        }

        try
        {
            await RenderLivePdfAsync().ConfigureAwait(false);
        }
        catch ( Exception error )
        {
            ShowOperationFailure( error, UiText.PDFSource );
        }
    }

    private void SetManualPdfZoom( double zoom )
    {
        var view = State.PdfView;
        view.FitWidth = view.FitPage = false;
        view.Zoom = PdfViewState.NormalizeZoom( zoom );
        ApplyLivePdfZoom();
    }

    private readonly SuppressionScope _settingPdfAlignment = new();

    private PageMarker? SelectedLiveSourceMarker()
    {
        if ( _pdfCalibrationKey is { } chosen )
        {
            var matches = _liveBaselinePages.Where( p => p.Key == chosen ).ToArray();
            return matches.Length == 1 ? matches[ 0 ] : null;
        }
        if ( State is { ActiveSide: BookSide.Original, ActivePath: { } path } )
        {
            var location = State.ViewFor( BookSide.Original, path ).Position;
            if ( location?.ElementId is { } id )
            {
                var markers = _liveBaselinePages.Where( p => p.Document == path && p.Key == path + "#" + id ).ToArray();
                if ( markers.Length == 1 )
                    return markers[ 0 ];
            }
            if ( location is not null )
            {
                var buffer = Session.Open( BookSide.Original, path );
                var offset = ResolveSourceOffset( buffer, location, 0 );
                var sourcePage = Book.GetSourceOutline( buffer.ValidPreview ).LastOrDefault( p => p.Kind == SourceLandmarkKind.PrintedPage && p.Offset <= offset );
                if ( sourcePage is not null )
                {
                    var matches = _liveBaselinePages.Where( p => p.Key == path + "#" + sourcePage.Id ).ToArray();
                    if ( matches.Length == 1 )
                        return matches[ 0 ];
                }
                return null;
            }
        }
        var projected = _liveChange is null ? null : LiveComparison?.Before.PageAt( _liveChange.BeforeStart );
        return projected is null ? null : _liveBaselinePages.FirstOrDefault( p => p.Key == projected.Key );
    }

    private void UpdateLivePdfControls()
    {
        UpdatePdfContinuousControls();
        using ( _settingPdfAlignment.Enter() )
        {
            var page = _pdfAlignment.Page;
            page.Maximum = Math.Max( 1, _scan.PageCount );
            page.Value = Session.Project.PdfPage;
            page.IsEnabled = _scan.PageCount > 0;
            var offset = _pdfAlignment.Offset;
            offset.Value = Session.Project.PageMapping.Offset;
            offset.IsEnabled = _scan.PageCount > 0;
            var follow = _pdfAlignment.Follow;
            follow.IsChecked = State.FollowPdf;
            follow.IsEnabled = _scan.PageCount > 0;
        }
        RefreshPdfAnchorChoices();
        UpdatePdfVerificationControls();
        UpdatePdfAppearanceControls();
    }

    internal async Task FollowLivePdfAsync( bool allowNavigation = true )
    {
        if ( _pdfRetired )
            return;
        RefreshPdfAnchorChoices();
        var label = _pdfAlignment.Mapping;
        var marker = SelectedLiveSourceMarker();
        if ( Session.Project.PdfContent.IsDefault )
        {
            label.Text = UiText.NoPDFLoaded2;
            return;
        }
        if ( marker is null )
        {
            label.Text = _pdfCalibrationKey is null ? UiText.NoSourcePageMarkerAtThisLocationChangeChoose : UiText.Format( UiText.MissingOrAmbiguousOriginalMarker, _pdfCalibrationKey );
            return;
        }
        var mapping = Session.Project.PageMapping.Describe( marker, _liveBaselinePages );
        var resolved = mapping.PdfPage;
        label.Text = MappingDescription( marker, mapping );
        Describe( label, label.Text );
        QueuePositionStatus();
        if ( !resolved.HasValue || resolved > _scan.PageCount || !allowNavigation || _pdfCalibrationKey is not null || !State.FollowPdf || !State.SyncScrolling || State.EffectiveSyncMode != SynchronizationMode.Locked || !State.EffectiveSyncGroup.HasFlag( SyncPanes.Pdf ) || !State.EffectiveSyncGroup.HasFlag( ActiveSyncPane ) || PdfFocused || Session.Project.PdfPage == resolved )
            return;
        Session.ShowPdfPage( resolved.Value );
        try
        {
            await RenderLivePdfAsync().ConfigureAwait(false);
        }
        catch ( Exception ex )
        {
            ShowOperationFailure( ex, UiText.PDFSource, UiText.PDFRenderingFailedMessage );
        }
    }

    private const string RemovePdfCommand = "remove-pdf-source";

    /// <summary>
    /// Detaches the scan after confirmation: pending renders stop, the calibration and verifications go with it and the
    /// comparison returns to two books. Both books and the PDF file on disk stay as they are.
    /// </summary>
    private async Task RemoveLivePdfAsync()
    {
        if ( Session.Project.PdfContent.IsDefault )
            return;
        var session = Session;
        if ( await Choices.RemoveSourceAsync( this, Session.Project.PdfName ?? UiText.PDF, UiText.RemovePdfConsequence ).ConfigureAwait(false) != ConfirmationChoice.Discard
            || !ReferenceEquals( session, Session ) || Session.Project.PdfContent.IsDefault )
            return;
        if ( FileWriteInProgress )
        {
            throw new BookOperationRefusedException( UiText.WaitForTheFileWriteBeforeReplacingTheSource );
        }

        ClearLivePdfData();
        PdfFocused = false;
        State.ThreeWay = false;
        State.OriginalReferenceHidden = false;
        State.PdfView = new();
        Session.RemovePdf();
        await RefreshLiveAsync().ConfigureAwait(false);
        GlobalStatus.Text = UiText.PdfSourceRemoved;
    }

    private void ClearLivePdfData()
    {
        _scan.Clear();
        ForgetPdfText();
        _pdfDisplayOperation.Cancel();
        PdfRenderer.Bind( default );
        if ( _livePdfImage is not null )
        {
            _livePdfImage.Source = null;
        }

        _pdfInspection.Image.Source = null;

        _scan.ReleaseRaster();
        UpdatePdfInspector();
    }

    private void DisposeLivePdf()
    {
        _pdfRetired = true;
        _pdfDisplayOperation.Cancel();
        if ( _livePdfImage is not null )
        {
            _livePdfImage.Source = null;
        }

        _pdfInspection.Image.Source = null;

        _scan.ReleaseRaster();
        // A successor window renders the same PDF through the shared page cache and releases it when it closes.
        if ( !_handedOver )
        {
            PdfRenderer.Dispose();
        }
    }

    private void RegisterPdfCommands()
    {
        _commandRouter.Register( "pdf-previous", () => MoveLivePdfAsync( - 1 ), PdfUnavailable );
        _commandRouter.Register( RemovePdfCommand, RemoveLivePdfAsync, () => Session.Project.PdfContent.IsDefault ? UiText.NoPDFLoaded2 : FileWriteInProgress ? UiText.WaitForTheCurrentFileWriteToFinish : null );
        _commandRouter.Register( "pdf-next", () => MoveLivePdfAsync( 1 ), PdfUnavailable );
        _commandRouter.Register( "verify-pdf", () =>
        {
            TogglePdfVerification();
            UpdateSelectedChangeDetails();
        }, PdfVerificationUnavailable );
        _commandRouter.Register( "pdf-reference-region", () => EditPdfRegionAsync( false ), PdfRegionUnavailable );
        _commandRouter.Register( "pdf-clear-region", () => EditPdfRegionAsync( true ), PdfRegionUnavailable );
        _commandRouter.Register( "pdf-retry", () => RenderLivePdfAsync(), PdfUnavailable );
        _commandRouter.Register( "pdf-night-colors", TogglePdfNightColorsAsync, PdfUnavailable );
        _commandRouter.Register( "pdf-continuous", TogglePdfContinuousAsync, PdfUnavailable );
        _commandRouter.Register( [ "pdf-fit", "pdf-fit-page" ], FitLivePdf, _ => PdfUnavailable() );
        _commandRouter.Register( [ "pdf-zoom-in", "pdf-zoom-out" ],
            id => SetManualPdfZoom( PdfZoom.Stepped( State.PdfView.Zoom, id == "pdf-zoom-in" ) ), _ => PdfUnavailable() );
        _commandRouter.Register( [ "set-anchor", "remove-anchor" ], ChangePdfAnchorAsync, PdfAnchorUnavailable );
        _commandRouter.Register( "reset-anchors", ResetPdfAnchorsAsync, () => PdfAnchorUnavailable( "reset-anchors" ) );
    }

    private void FitLivePdf( string id )
    {
        var view = State.PdfView;
        view.FitPage = id == "pdf-fit-page";
        view.FitWidth = !view.FitPage;
        ApplyLivePdfZoom();
    }

    /// <summary>Removes the selected anchor, or calibrates or clears the selected marker's anchors on the shown page.</summary>
    private async Task ChangePdfAnchorAsync( string id )
    {
        CancelSynchronization();
        var marker = SelectedLiveSourceMarker();
        if ( id == "remove-anchor" && _pdfSelectedAnchor is { } selectedAnchor )
        {
            Session.RemovePdfAnchor( selectedAnchor );
            _pdfSelectedAnchor = null;
            await ShowChangedMappingAsync().ConfigureAwait(false);
            return;
        }
        if ( marker is null || Session.Project.PdfContent.IsDefault )
        {
            GlobalStatus.Text = UiText.SelectAnOriginalPageMarkerOrAChangeWith;
            return;
        }
        if ( id == "set-anchor" )
        {
            Session.CalibratePdfPage( marker, Session.Project.PdfPage );
        }
        else
        {
            Session.RemovePdfAnchors( marker.Key );
        }

        await ShowChangedMappingAsync().ConfigureAwait(false);
    }

    private async Task ResetPdfAnchorsAsync()
    {
        CancelSynchronization();
        Session.ResetPdfAnchors();
        await ShowChangedMappingAsync().ConfigureAwait(false);
    }

    /// <summary>Marks the project unsaved and follows the PDF to the page the changed mapping selects.</summary>
    private Task ShowChangedMappingAsync()
    {
        SaveLabel.Text = UiText.Unsaved;
        return FollowLivePdfAsync();
    }

    private string? PdfUnavailable() => Session.Project.PdfContent.IsDefault ? UiText.OpenAnOriginalPDFFirst : null;
}
