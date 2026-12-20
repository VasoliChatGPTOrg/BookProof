using Vipl.BookProof.Workspaces.Compare;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private static bool IndependentChoice( string id ) => id is ReferenceSourceCommands.Original or ReferenceSourceCommands.Pdf;

    private ReferenceSourceState CurrentReferences() => new( State, Session.Project.Before is not null, !Session.Project.PdfContent.IsDefault );

    private void RegisterReferenceSources()
    {
        ReferenceSourceCommands commands = new( CurrentReferences, ApplyReferenceVisibilityAsync, UiText.Lookup );
        _commandRouter.Register( [ ReferenceSourceCommands.Original, ReferenceSourceCommands.Pdf ], commands.ExecuteAsync, commands.Unavailable );
    }

    /// <summary>Rebuild only the visible panes. The attached books, scan alignment and synchronization settings survive.</summary>
    private async Task ApplyReferenceVisibilityAsync( ReferenceVisibility change )
    {
        CaptureWorkspaceReading();
        CancelSynchronization();
        State.OriginalReferenceHidden = change.HideOriginal;
        State.ThreeWay = change.ShowPdf;
        if ( !change.ShowPdf )
        {
            PdfFocused = false;
        }
        if ( change.HideOriginal && State.ActiveSide == BookSide.Original )
        {
            ActiveDocument.SelectSideForRebuild( BookSide.Revision );
        }
        await RefreshAfterDraftEditAsync();
        GlobalStatus.Text = change.Status;
    }
}
