using Avalonia.Layout;
using Avalonia.Media.Imaging;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private Bitmap? _livePdfBitmap;
    private Image? _livePdfImage;
    private ScrollViewer? _livePdfViewport;
    private NumericUpDown? _livePdfPageInput;
    private TextBlock? _livePdfZoomLabel;

    internal PdfPageCache PdfRenderer { get; set; }

    private TextBlock? _livePdfRenderStatus;
    private Button? _livePdfRetry;
    private bool _livePdfRendering;
    private string? _livePdfRenderError;
    private int _livePdfCount;
    private readonly LatestOperation _pdfDisplayOperation = new();
    private double _livePdfZoom = 1;
    private bool _pdfFitWidth = true, _pdfFitPage, _pdfRetired, _restoringPdf;
    private string? _livePdfSourcePath;

    private bool _pdfFocused
    {
        get => State.PdfFocused;
        set => State.PdfFocused = value;
    }

    internal int LivePdfCount => _livePdfCount;

    internal Task LoadLivePdfAsync( byte[] bytes, string name, bool markDirty = true, string? sourcePath = null )
        => LoadLivePdfContentAsync( [ .. bytes ], name, markDirty: markDirty, sourcePath: sourcePath );

    private async Task LoadLivePdfContentAsync( ImmutableArray<byte> bytes, string name, bool preserveMapping = false, bool markDirty = true, string? sourcePath = null, PdfSourceInfo? prepared = null )
    {
        if ( FileWriteInProgress )
        {
            throw new InvalidOperationException( UiText.WaitForTheFileWriteBeforeReplacingTheSource );
        }

        var ( count, identity ) = prepared ?? await _files.PreparePdfAsync( bytes, default );
        if ( _pdfRetired )
            return;
        var replaced = !Session.Project.PdfContent.IsDefault && !preserveMapping;
        if ( !preserveMapping )
        {
            CaptureWorkspaceReading();
        }

        _pdfDisplayOperation.Cancel();
        PdfRenderer.Bind( bytes );
        _livePdfCount = count;
        _livePdfIdentity = identity;
        Session.Project.PdfContent = bytes;
        Session.Project.PdfName = name;
        _livePdfSourcePath = sourcePath;
        Session.Project.PdfPage = preserveMapping ? Math.Clamp( Session.Project.PdfPage, 1, count ) : 1;
        if ( !preserveMapping )
        {
            Session.Project.PageMapping = new();
            Session.Project.PdfRegions.Clear();
            Session.Project.PdfVerifications.Clear();
        }
        if ( !preserveMapping )
        {
            State.PdfView = new();
        }

        _livePdfZoom = State.PdfView.Zoom;
        _pdfFitWidth = State.PdfView.FitWidth;
        _pdfFitPage = State.PdfView.FitPage;
        if ( markDirty )
        {
            Session.Touch();
        }

        _restoringPdf = true;
        try
        {
            await RenderLivePdfAsync();
            if ( !_pdfRetired && ( bytes == Session.Project.PdfContent ) )
            {
                await RefreshLiveAsync( false );
            }
        }
        finally
        {
            _restoringPdf = false;
        }
        if ( replaced )
        {
            GlobalStatus.Text = UiText.PDFReplacedCalibrationResetForTheNewScan;
        }
    }

    private Control LivePdfPane()
    {
        var grid = new Grid
        {
            RowDefinitions = new( "Auto,*" )
        };
        if ( Session.Project.PdfContent.IsDefault )
            return SourcePane( "ORIGINAL PDF",
                "No PDF loaded",
                new StackPanel
                {
                    Margin = new Thickness( 20 ),
                    Spacing = 12,
                    Children =
                    {
                        new TextBlock
                {
                    Text = UiText.OpenTheOriginalScannedPDFToCompareAllThree,
                    TextWrapping = TextWrapping.Wrap
                },
                        Cmd( "open-pdf", UiText.OpenPDF, "pdf-source" )
                    }
                } );
        _livePdfZoom = State.PdfView.Zoom;
        _pdfFitWidth = State.PdfView.FitWidth;
        _pdfFitPage = State.PdfView.FitPage;
        var toolbar = new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness( 4 )
        };
        _livePdfPageInput = new NumericUpDown
        {
            Minimum = 1,
            Maximum = Math.Max( 1, _livePdfCount ),
            Value = Session.Project.PdfPage,
            Width = 62,
            MinHeight = 27,
            ShowButtonSpinner = false
        };
        Avalonia.Automation.AutomationProperties.SetName( _livePdfPageInput, UiText.PDFPage );
        _livePdfPageInput.ValueChanged += async ( _, _ ) =>
        {
            var page = Math.Clamp( ( int ) ( _livePdfPageInput.Value ?? 1 ), 1, Math.Max( 1, _livePdfCount ) );
            if ( page == Session.Project.PdfPage )
                return;
            Session.Project.PdfPage = page;
            Session.Touch();
            PdfNavigationChanged();
            try
            {
                await RenderLivePdfAsync();
            }
            catch ( Exception ex )
            {
                GlobalStatus.Text = ex.Message;
            }
        };
        _livePdfZoomLabel = Text( UiText.FitWidth, "muted" );
        foreach ( var control in new Control[]
        {
            PdfIconButton( "pdf-previous", "Previous PDF page", "previous" ),
            _livePdfPageInput,
            Text( $"/ {_livePdfCount}", "muted" ),
            PdfIconButton( "pdf-next", "Next PDF page", "next" ),
            PdfIconButton( "pdf-fit", "Fit width", "fit-width" ),
            PdfIconButton( "pdf-fit-page", "Fit PDF page", "pages" ),
            PdfIconButton( "pdf-zoom-out", "Zoom out PDF", "zoom-out" ),
            PdfIconButton( "pdf-zoom-in", "Zoom in PDF", "zoom-in" ),
            _livePdfZoomLabel
        } )
        {
            control.Margin = new Thickness( 2 );
            toolbar.Children.Add( control );
        }
        grid.Children.Add( toolbar );
        _livePdfImage = new PdfReferenceImage
        {
            Source = _livePdfBitmap,
            Stretch = Stretch.Uniform,
            VerticalAlignment = VerticalAlignment.Top,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness( 8 ),
            IsVisible = !_livePdfRendering && _livePdfRenderError is null
        };
        ( ( PdfReferenceImage ) _livePdfImage ).Bind( PdfReferenceImage.RegionBrushProperty, this.GetResourceObservable( "Studio.Accent" ) );
        var regionMenu = new ContextMenu();
        foreach ( var ( id, label ) in new[]
        {
            ( "pdf-reference-region", "Set reference rectangle…" ),
            ( "pdf-clear-region", "Clear reference rectangle" )
        } )
        {
            regionMenu.Items.Add( PdfMenuItem( id, label ) );
        }
        regionMenu.Items.Add( new Separator() );
        regionMenu.Items.Add( PdfMenuItem( "pdf-night-colors", "Night colors (display only)", true ) );
        _livePdfImage.ContextMenu = regionMenu;
        UpdatePdfReferenceRegion();
        UpdatePdfAppearanceControls();
        var scroll = new ScrollViewer
        {
            Content = _livePdfImage,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto
        };
        _livePdfViewport = scroll;
        Place( grid, scroll, 1 );
        scroll.SizeChanged += ( _, _ ) => ApplyLivePdfZoom();
        scroll.ScrollChanged += ( _, _ ) => CapturePdfReading();
        _livePdfRenderStatus = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap
        };
        _livePdfRetry = Cmd( "pdf-retry", UiText.RetryPage, "redo" );
        _livePdfRetry.HorizontalAlignment = HorizontalAlignment.Left;
        Place( grid, new StackPanel
        {
            Margin = new Thickness( 16 ),
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Top,
            Children = { _livePdfRenderStatus, _livePdfRetry }
        }, 1 );
        UpdatePdfRenderStatus();
        var pane = SourcePane( "ORIGINAL PDF", Session.Project.PdfName ?? "PDF", grid, role: "Read-only" );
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
            if ( !_rendering && !_restoringLocations && !_synchronizing )
            {
                ActivatePdfSource();
            }
        };
        return pane;
    }

    private Button PdfIconButton( string id, string label, string icon )
    {
        var button = Cmd( id, label, icon );
        button.Content = Glyph( icon );
        button.Width = 27;
        button.MinHeight = 27;
        button.Padding = new Thickness( 4 );
        return button;
    }

    internal void ActivatePdfSource()
    {
        if ( !_pdfFocused )
        {
            CancelSynchronization();
        }

        _pdfFocused = true;
        UpdateDocumentStatus();
        UpdateEditorContext();
        UpdateStyleInspector();
    }

    internal void ActivateBookSource( BookSide side, string path )
    {
        var book = Session.BookFor( side );
        if ( book is null )
            return;
        if ( _pdfFocused || State.ActiveSide != side )
        {
            CancelSynchronization();
        }

        ClearResourceInspection();
        if ( !WorkspaceState.IsTextResource( book, path ) )
        {
            path = State.ResourceFor( side, book ) ?? book.Documents.First().Path;
        }

        if ( book.AllDocuments.All( d => d.Path != path ) )
        {
            State.Scope = BookViewScope.CurrentHtml;
        }

        if ( side == BookSide.Original && State.Mode == WorkMode.Edit )
        {
            SetWorkMode( WorkMode.Compare );
        }

        _pdfFocused = false;
        State.ActiveSide = side;
        State.ActivePath = path;
        State.ActiveResources[ side ] = path;
        var view = State.ViewFor( side, path );
        view.Editor = book.AllDocuments.Any( d => d.Path == path ) ? view.Editor ?? EditorView.Design : EditorView.Code;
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
        if ( bytes.IsDefault || _livePdfCount == 0 )
            return;
        var page = Math.Clamp( Session.Project.PdfPage, 1, _livePdfCount );
        using var display = _pdfDisplayOperation.Begin();
        bool Current() => display.IsCurrent && !_pdfRetired && bytes == Session.Project.PdfContent;
        var night = State.PdfView.NightColors;
        if ( State.PdfView.Page != page )
        {
            State.PdfView.Page = page;
            State.PdfView.ViewportX = State.PdfView.ViewportY = 0;
            if ( _livePdfViewport is not null )
            {
                _livePdfViewport.Offset = default;
            }
        }
        _livePdfRendering = true;
        _livePdfRenderError = null;
        UpdatePdfRenderStatus();
        try
        {
            var png = await PdfRenderer.GetAsync( page );
            if ( !Current() )
                return;
            Bitmap image;
            await _pdfDisplayGate.WaitAsync( display.Token );
            try
            {
                if ( !Current() )
                    return;
                image = await Task.Run( () => PdfDisplayBitmap.Create( png, night ), display.Token );
            }
            finally
            {
                _pdfDisplayGate.Release();
            }
            if ( !Current() )
            {
                image.Dispose();
                return;
            }
            var restoring = _restoringPdf;
            _restoringPdf = true;
            try
            {
                _livePdfRenderedPage = page;
                var old = _livePdfBitmap;
                _livePdfBitmap = image;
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

                _livePdfRendering = false;
                UpdatePdfRenderStatus();
                ApplyLivePdfZoom();
                UpdateLivePdfControls();
                UpdatePdfReferenceRegion();
                UpdateLayout();
                RestorePdfReading();
                UpdateLayout();
            }
            finally
            {
                _restoringPdf = restoring;
            }
            QueuePositionStatus();
            UpdateSelectedChangeDetails();
            if ( _pdfFocused )
            {
                UpdateDocumentStatus();
            }
        }
        catch ( Exception ex )
        {
            if ( !Current() )
                return;
            _livePdfRendering = false;
            _livePdfRenderError = $"PDF page {page} could not be rendered. Use Render this PDF page again to retry.\n{ex.Message}";
            UpdatePdfRenderStatus();
            throw;
        }
    }

    private void UpdatePdfRenderStatus()
    {
        UpdatePdfInspector();
        if ( _livePdfImage is not null )
        {
            _livePdfImage.IsVisible = !_livePdfRendering && _livePdfRenderError is null;
        }

        if ( _livePdfRetry is not null )
        {
            _livePdfRetry.IsVisible = _livePdfRenderError is not null;
        }

        if ( _livePdfRenderStatus is null )
            return;
        _livePdfRenderStatus.Text = _livePdfRendering ? UiText.Format( UiText.RenderingPDFPage, Session.Project.PdfPage ) : _livePdfRenderError;
        _livePdfRenderStatus.IsVisible = _livePdfRendering || _livePdfRenderError is not null;
        Avalonia.Automation.AutomationProperties.SetName( _livePdfRenderStatus, _livePdfRenderStatus.Text ?? "" );
    }

    private void ApplyLivePdfZoom()
    {
        if ( _livePdfImage is null || _livePdfBitmap is null )
            return;
        var fallbackWidth = StudioLayout.Number( "PdfViewport.FallbackWidth" );
        var minimumFit = StudioLayout.Number( "PdfViewport.MinimumFit" );
        var inset = StudioLayout.Number( "PdfViewport.FitInset" );
        var available = _livePdfViewport?.Bounds.Width ?? fallbackWidth;
        if ( _pdfFitWidth || _pdfFitPage )
        {
            _livePdfZoom = Math.Max( minimumFit, available - inset ) / _livePdfBitmap.Size.Width;
        }

        if ( _pdfFitPage )
        {
            _livePdfZoom = Math.Min( _livePdfZoom, Math.Max( minimumFit, ( _livePdfViewport?.Bounds.Height ?? StudioLayout.Number( "PdfViewport.FallbackHeight" ) ) - inset ) / _livePdfBitmap.Size.Height );
        }

        _livePdfImage.Width = _livePdfBitmap.Size.Width * _livePdfZoom;
        _livePdfImage.Height = _livePdfBitmap.Size.Height * _livePdfZoom;
        State.PdfView.Zoom = _livePdfZoom;
        State.PdfView.FitWidth = _pdfFitWidth;
        State.PdfView.FitPage = _pdfFitPage;
        UpdatePdfAppearanceControls();
        UpdateZoomStatus();
    }

    private async Task MoveLivePdfAsync( int delta )
    {
        if ( _livePdfCount == 0 )
            return;
        var page = Math.Clamp( Session.Project.PdfPage + delta, 1, _livePdfCount );
        if ( page == Session.Project.PdfPage )
            return;
        Session.Project.PdfPage = page;
        Session.Touch();
        if ( State.ThreeWay && State.Mode == WorkMode.Compare )
        {
            PdfNavigationChanged();
        }

        await RenderLivePdfAsync();
    }

    private bool _settingPdfAlignment;

    private PageMarker? SelectedLiveSourceMarker()
    {
        if ( _pdfCalibrationKey is { } chosen )
        {
            var matches = _liveBaselinePages.Where( p => p.Key == chosen ).ToArray();
            return matches.Length == 1 ? matches[ 0 ] : null;
        }
        if ( State.ActiveSide == BookSide.Original && State.ActivePath is { } path )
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
        var projected = _liveChange is null ? null : _liveComparison?.Before.PageAt( _liveChange.BeforeStart );
        return projected is null ? null : _liveBaselinePages.FirstOrDefault( p => p.Key == projected.Key );
    }

    private void UpdateLivePdfControls()
    {
        _settingPdfAlignment = true;
        try
        {
            var page = _pdfAlignmentPageControl;
            page.Maximum = Math.Max( 1, _livePdfCount );
            page.Value = Session.Project.PdfPage;
            page.IsEnabled = _livePdfCount > 0;
            var offset = _pdfOffsetControl;
            offset.Value = Session.Project.PageMapping.Offset;
            offset.IsEnabled = _livePdfCount > 0;
            var follow = _pdfFollowControl;
            follow.IsChecked = State.FollowPdf;
            follow.IsEnabled = _livePdfCount > 0;
        }
        finally
        {
            _settingPdfAlignment = false;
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
        var label = _pdfMappingControl;
        var marker = SelectedLiveSourceMarker();
        if ( Session.Project.PdfContent.IsDefault )
        {
            label.Text = UiText.NoPDFLoaded2;
            return;
        }
        if ( marker is null )
        {
            label.Text = _pdfCalibrationKey is null ? "No source page marker at this location/change. Choose an original EPUB marker." : "Missing or ambiguous original marker · " + _pdfCalibrationKey;
            return;
        }
        var mapping = Session.Project.PageMapping.Describe( marker, _liveBaselinePages );
        var resolved = mapping.PdfPage;
        label.Text = MappingDescription( marker, mapping );
        Describe( label, label.Text );
        QueuePositionStatus();
        if ( !resolved.HasValue || resolved > _livePdfCount || !allowNavigation || _pdfCalibrationKey is not null || !State.FollowPdf || !State.SyncScrolling || State.EffectiveSyncMode != SynchronizationMode.Locked || !State.EffectiveSyncGroup.HasFlag( SyncPanes.Pdf ) || !State.EffectiveSyncGroup.HasFlag( ActiveSyncPane ) || _pdfFocused || Session.Project.PdfPage == resolved )
            return;
        Session.Project.PdfPage = resolved.Value;
        try
        {
            await RenderLivePdfAsync();
        }
        catch ( Exception ex )
        {
            GlobalStatus.Text = UiText.Format( UiText.PDFRenderingFailedMessage, ex.Message );
        }
    }

    private void ClearLivePdfData()
    {
        _livePdfIdentity = null;
        _livePdfRenderedPage = 0;
        _pdfDisplayOperation.Cancel();
        _livePdfCount = 0;
        PdfRenderer.Bind( default );
        _livePdfRendering = false;
        _livePdfRenderError = null;
        if ( _livePdfImage is not null )
        {
            _livePdfImage.Source = null;
        }

        if ( _pdfInspectorImage is not null )
        {
            _pdfInspectorImage.Source = null;
        }

        _livePdfBitmap?.Dispose();
        _livePdfBitmap = null;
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

        if ( _pdfInspectorImage is not null )
        {
            _pdfInspectorImage.Source = null;
        }

        _livePdfBitmap?.Dispose();
        _livePdfBitmap = null;
        PdfRenderer.Dispose();
    }

    private void RegisterPdfCommands()
    {
        _commandRouter.Register( "pdf-previous", () => MoveLivePdfAsync( - 1 ) );
        _commandRouter.Register( "pdf-next", () => MoveLivePdfAsync( 1 ) );
        _commandRouter.Register( "verify-pdf", () =>
        {
            TogglePdfVerification();
            UpdateSelectedChangeDetails();
        } );
        _commandRouter.Register( "pdf-reference-region", () => EditPdfRegionAsync( false ) );
        _commandRouter.Register( "pdf-clear-region", () => EditPdfRegionAsync( true ) );
        _commandRouter.Register( "pdf-retry", () => RenderLivePdfAsync() );
        _commandRouter.Register( "pdf-night-colors", () => TogglePdfNightColorsAsync() );
        _commandRouter.Register( "pdf-fit", () =>
        {
            _pdfFitPage = false;
            _pdfFitWidth = true;
            ApplyLivePdfZoom();
        } );
        _commandRouter.Register( "pdf-fit-page", () =>
        {
            _pdfFitPage = true;
            _pdfFitWidth = false;
            ApplyLivePdfZoom();
        } );
        _commandRouter.Register( [ "pdf-zoom-in", "pdf-zoom-out" ],
            id =>
        {
            _pdfFitPage = false;
            _pdfFitWidth = false;
            _livePdfZoom = Math.Clamp( _livePdfZoom + ( id == "pdf-zoom-in" ? .25 : - .25 ), .1, 4 );
            ApplyLivePdfZoom();
        } );
        _commandRouter.Register( [ "set-anchor", "remove-anchor" ],
            async id =>
        {
            if ( PdfAnchorUnavailable( id ) is { } anchorReason )
            {
                GlobalStatus.Text = anchorReason;
                return;
            }
            CancelSynchronization();
            var marker = SelectedLiveSourceMarker();
            if ( id == "remove-anchor" && _pdfSelectedAnchor is { } selectedAnchor )
            {
                Session.Project.PageMapping.Anchors.Remove( selectedAnchor );
                _pdfSelectedAnchor = null;
                Session.Touch();
                SaveLabel.Text = UiText.Unsaved;
                await FollowLivePdfAsync();
                return;
            }
            if ( marker is null || Session.Project.PdfContent.IsDefault )
            {
                GlobalStatus.Text = UiText.SelectAnOriginalPageMarkerOrAChangeWith;
                return;
            }
            if ( id == "set-anchor" )
            {
                Session.Project.PageMapping.Calibrate( marker, Session.Project.PdfPage );
            }
            else
            {
                Session.Project.PageMapping.Anchors.RemoveAll( a => a.MarkerKey == marker.Key );
            }

            Session.Touch();
            SaveLabel.Text = UiText.Unsaved;
            await FollowLivePdfAsync();
        } );
        _commandRouter.Register( "reset-anchors",
            async () =>
        {
            CancelSynchronization();
            Session.Project.PageMapping.Anchors.Clear();
            Session.Touch();
            SaveLabel.Text = UiText.Unsaved;
            await FollowLivePdfAsync();
        } );
    }
}
