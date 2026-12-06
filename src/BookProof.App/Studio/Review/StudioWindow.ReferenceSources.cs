namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string OriginalReferenceCommand = "reference-original";
    private const string PdfReferenceCommand = "reference-pdf";

    /// <summary>Choices of a ribbon menu that are set independently of each other, so they show check boxes.</summary>
    private static bool IndependentChoice( string id ) => id is OriginalReferenceCommand or PdfReferenceCommand;

    private bool PdfAttached => !Session.Project.PdfContent.IsDefault;

    /// <summary>
    /// Why a reference's visibility cannot change. The revision is always in view and a comparison keeps at least one
    /// reference beside it, so the only visible reference cannot be put out of view.
    /// </summary>
    private string? ReferenceSourceUnavailable( string id )
    {
        if ( State.Mode != WorkMode.Compare )
            return UiText.ReferenceSourcesNeedComparison;
        var original = Session.Project.Before is not null;
        if ( id == OriginalReferenceCommand )
            return !original ? UiText.AttachOriginalToShowIt : State.OriginalPaneShown && !PdfAttached ? UiText.KeepOneReferenceVisible : null;
        return !PdfAttached ? UiText.AttachPdfToShowIt : State.ThreeWay && !original ? UiText.KeepOneReferenceVisible : null;
    }

    /// <summary>
    /// Puts one reference in or out of view. Nothing is detached: the original stays compared and the scan keeps its
    /// alignment, and drafts, review decisions, reading positions and the synchronization settings are untouched.
    /// </summary>
    private async Task ToggleReferenceSourceAsync( string id )
    {
        if ( Refused( ReferenceSourceUnavailable( id ) ) )
            return;
        CaptureWorkspaceReading();
        CancelSynchronization();
        string status;
        if ( id == OriginalReferenceCommand )
        {
            var hide = State.OriginalPaneShown;
            State.OriginalReferenceHidden = hide;
            // The scan takes the original's place as the visible reference.
            State.ThreeWay |= hide;
            if ( hide && State.ActiveSide == BookSide.Original )
            {
                State.ActiveSide = BookSide.Revision;
            }
            status = hide ? UiText.OriginalReferenceHiddenStatus : UiText.OriginalReferenceShownStatus;
        }
        else
        {
            State.ThreeWay = !State.ThreeWay;
            if ( !State.ThreeWay )
            {
                PdfFocused = false;
                State.OriginalReferenceHidden = false;
            }
            status = State.ThreeWay ? UiText.PdfReferenceShownStatus : UiText.PdfReferenceHiddenStatus;
        }

        await RefreshLiveAsync( false ).ConfigureAwait(false);
        GlobalStatus.Text = status;
    }

    private void RegisterReferenceSources() =>
        _commandRouter.Register( [ OriginalReferenceCommand, PdfReferenceCommand ], ToggleReferenceSourceAsync, ReferenceSourceUnavailable );
}
