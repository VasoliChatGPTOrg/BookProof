namespace Vipl.BookProof.PdfEvidence;

/// <summary>Connects the scan's commands to the view that shows it.</summary>
public sealed partial class PdfPagePresenter
{
    public void RegisterCommands<T>( CommandRegistry<T> router, Func<string, string> text ) where T : ICommandDeclaration
    {
        PdfCommands commands = new( () => host.Evidence, () => host.Writing, text );
        commands.Register( router,
            new( MoveLivePdfAsync,
                ApplyLivePdfZoom,
                zoomIn => SetManualPdfZoom( PdfZoom.Stepped( State.PdfView.Zoom, zoomIn ) ),
                RenderLivePdfAsync,
                TogglePdfNightColorsAsync,
                TogglePdfContinuousAsync ),
            new( SelectedLiveSourceMarker, () => SelectedAnchor, () => SelectedAnchor = null, host.CancelSynchronization, ShowChangedMappingAsync ),
            new( host.ConfirmRemovalAsync, Clear, ShowRemovalAsync ),
            new( PdfPageReady,
                () => host.Change is not null,
                () => CurrentPdfVerification() is not null,
                () => VerificationContext( Session.Project.PdfPage ) is not null,
                EditPdfRegionAsync,
                VerifySelectedChange ) );
    }

    /// <summary>Marks the project unsaved and follows the PDF to the page the changed mapping selects.</summary>
    private Task ShowChangedMappingAsync()
    {
        host.MarkUnsaved();
        return FollowLivePdfAsync();
    }

    private async Task ShowRemovalAsync()
    {
        await host.RefreshAfterStructureChangeAsync();
        host.ShowStatus( PdfEvidenceText.PdfSourceRemoved );
    }
}
