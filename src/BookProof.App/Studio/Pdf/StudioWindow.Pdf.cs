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

        var ( count, identity ) = prepared ?? await _files.Scans.PrepareAsync( bytes, CancellationToken.None );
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

    private void UpdateLivePdfControls() => PdfPages.UpdateLivePdfControls();

    internal Task FollowLivePdfAsync( bool allowNavigation = true ) => PdfPages.FollowLivePdfAsync( allowNavigation );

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
        PdfPages.UpdatePdfInspector();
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

    private PdfEvidenceSession? ScanSession => SessionParticipants?.Find<PdfEvidenceSession>();

    private void RegisterPdfCommands()
    {
        PdfCommands commands = new( () => ScanSession, () => FileWriteInProgress, UiText.Lookup );
        commands.Register( _commandRouter,
            new( PdfPages.MoveLivePdfAsync, PdfPages.ApplyLivePdfZoom, zoomIn => PdfPages.SetManualPdfZoom( PdfZoom.Stepped( State.PdfView.Zoom, zoomIn ) ),
                RenderLivePdfAsync, PdfPages.TogglePdfNightColorsAsync, PdfPages.TogglePdfContinuousAsync ),
            new( PdfPages.SelectedLiveSourceMarker, () => PdfPages.SelectedAnchor, () => PdfPages.SelectedAnchor = null, CancelSynchronization, ShowChangedMappingAsync ),
            new( ConfirmPdfRemovalAsync, ClearLivePdfData, RefreshRemovedPdfAsync ),
            new( PdfPages.PdfPageReady,
                () => _liveChange is not null,
                () => CurrentPdfVerification() is not null,
                () => PdfPages.VerificationContext( Session.Project.PdfPage ) is not null,
                PdfPages.EditPdfRegionAsync,
                PdfPages.VerifySelectedChange ) );
    }

    /// <summary>Marks the project unsaved and follows the PDF to the page the changed mapping selects.</summary>
    private Task ShowChangedMappingAsync()
    {
        SaveLabel.Text = ShellText.Unsaved;
        return FollowLivePdfAsync();
    }

    private string? PdfUnavailable() => PdfCommands.Unavailable( ScanSession, UiText.Lookup );
}
