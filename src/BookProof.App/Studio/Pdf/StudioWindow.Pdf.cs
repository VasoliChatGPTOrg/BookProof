namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly LivePdfScan _scan = new();
    internal PdfPageCache PdfRenderer { get; set; }

    // Session: reset by ClearLivePdfData.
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

        var ( count, identity ) = prepared ?? await _files.PreparePdfAsync( bytes, CancellationToken.None );
        var pageSizes = await Task.Run( () => PdfPages.PdfPageSizes( bytes ) );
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
        ScanText.ReadPdfText( bytes );

        using ( _restoringPdf.Enter() )
        {
            await RenderLivePdfAsync();
            if ( !_pdfRetired && bytes == Session.Project.PdfContent )
            {
                await RefreshAfterDraftEditAsync();
            }
        }
        if ( replaced )
        {
            GlobalStatus.Text = UiText.PDFReplacedCalibrationResetForTheNewScan;
        }
    }

    private Button PdfIconButton( string id, string label, string icon ) => IconCommand( id, label, icon, StudioClasses.PdfIconCommand );

    internal void ActivatePdfSource()
    {
        // The reader takes the scan over from a synchronization that is still moving it.
        if ( PdfPages.Continuous is { } continuous )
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
                var offset = Linked.ResolveSourceOffset( buffer, location, 0 );
                var sourcePage = Book.GetSourceOutline( buffer.ValidPreview ).LastOrDefault( p => p.Kind == SourceLandmarkKind.PrintedPage && p.Offset <= offset );
                if ( sourcePage is null )
                    return null;
                var matches = _liveBaselinePages.Where( p => p.Key == path + "#" + sourcePage.Id ).ToArray();
                return matches.Length == 1 ? matches[ 0 ] : null;
            }
        }
        var projected = _liveChange is null ? null : LiveComparison?.Before.PageAt( _liveChange.BeforeStart );
        return projected is null ? null : _liveBaselinePages.FirstOrDefault( p => p.Key == projected.Key );
    }

    private void UpdateLivePdfControls()
    {
        PdfPages.UpdatePdfContinuousControls();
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
            label.Text = PdfEvidenceText.NoPDFLoaded2;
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
            await RenderLivePdfAsync();
        }
        catch ( Exception ex )
        {
            ShowOperationFailure( ex, PdfEvidenceText.PDFSource, UiText.PDFRenderingFailedMessage );
        }
    }

    private async Task<bool> ConfirmPdfRemovalAsync( string? name ) =>
        await Choices.RemoveSourceAsync( this, name ?? UiText.PDF, UiText.RemovePdfConsequence ) == ConfirmationChoice.Discard && !_closed;

    private async Task RefreshRemovedPdfAsync()
    {
        await RefreshAfterStructureChangeAsync();
        GlobalStatus.Text = UiText.PdfSourceRemoved;
    }

    private void ClearLivePdfData()
    {
        _scan.Clear();
        ScanText.ForgetPdfText();
        _pdfDisplayOperation.Cancel();
        PdfRenderer.Bind( default );
        PdfPages.DisplayedImage?.Source = null;

        _pdfInspection.Image.Source = null;

        _scan.ReleaseRaster();
        UpdatePdfInspector();
    }

    private void DisposeLivePdf()
    {
        _pdfRetired = true;
        _pdfDisplayOperation.Cancel();
        PdfPages.DisplayedImage?.Source = null;

        _pdfInspection.Image.Source = null;

        _scan.ReleaseRaster();
        // A successor window renders the same PDF through the shared page cache and releases it when it closes.
        if ( !_handedOver )
        {
            PdfRenderer.Dispose();
        }
    }

    private PdfEvidenceSession? ScanSession => _sessionScope?.Find<PdfEvidenceSession>();

    private void RegisterPdfCommands()
    {
        PdfCommands commands = new( () => ScanSession, () => FileWriteInProgress, UiText.Lookup );
        commands.Register( _commandRouter,
            new( PdfPages.MoveLivePdfAsync, PdfPages.ApplyLivePdfZoom, zoomIn => SetManualPdfZoom( PdfZoom.Stepped( State.PdfView.Zoom, zoomIn ) ),
                RenderLivePdfAsync, PdfPages.TogglePdfNightColorsAsync, PdfPages.TogglePdfContinuousAsync ),
            new( SelectedLiveSourceMarker, () => _pdfSelectedAnchor, () => _pdfSelectedAnchor = null, CancelSynchronization, ShowChangedMappingAsync ),
            new( ConfirmPdfRemovalAsync, ClearLivePdfData, RefreshRemovedPdfAsync ),
            new( PdfPages.PdfPageReady, () => _liveChange is not null, () => CurrentPdfVerification() is not null,
                () => PdfPages.VerificationContext( Session.Project.PdfPage ) is not null, PdfPages.EditPdfRegionAsync, PdfPages.VerifySelectedChange ) );
    }

    /// <summary>Marks the project unsaved and follows the PDF to the page the changed mapping selects.</summary>
    private Task ShowChangedMappingAsync()
    {
        SaveLabel.Text = UiText.Unsaved;
        return FollowLivePdfAsync();
    }

    private string? PdfUnavailable() => PdfCommands.Unavailable( ScanSession, UiText.Lookup );
}
