using Vipl.BookProof.Workspaces.Compare.Localization;

namespace Vipl.BookProof.App.Dialogs;

/// <summary>Asks each decision through a themed confirmation dialog owned by the requesting window.</summary>
internal sealed class StudioChoices : IStudioChoices
{
    public Task<ConfirmationChoice> UnsavedProjectAsync( Window owner ) =>
        DialogViewWindow.ShowAsync<ConfirmationChoice>( owner, new ConfirmationDialog( "StudioUnsavedDialog", StudioClasses.ConfirmChangesDialog, ShellText.UnsavedProject,
            UiText.SaveTheCurrentProjectBeforeContinuingSaveIncludesAll,
            ( ControlsText.Save, ConfirmationChoice.Save ), ( UiText.Discard, ConfirmationChoice.Discard ) ) );

    public Task<ConfirmationChoice> CloseDocumentAsync( Window owner, DocumentLocation location ) =>
        DialogViewWindow.ShowAsync<ConfirmationChoice>( owner,
            new ConfirmationDialog( "StudioCloseDocumentDialog",
                StudioClasses.CloseDocumentDialog,
                DocumentSurfacesText.CloseDocument,
                UiText.Format( UiText.ThisDocumentHasAnUnappliedDraftSaveProjectIncludes, UiText.Caption( location.Side ), location.Path ),
                ( UiText.SaveProjectThenClose, ConfirmationChoice.Save ),
                ( UiText.DiscardThisDraft, ConfirmationChoice.Discard ),
                fixedHeight: true ) );

    public Task<ConfirmationChoice> ReplacePdfAsync( Window owner ) =>
        DialogViewWindow.ShowAsync<ConfirmationChoice>( owner, new ConfirmationDialog( "StudioReplacePdfDialog", StudioClasses.ReplacePdfDialog, UiText.ReplaceSourcePDF,
            UiText.SaveTheCurrentProjectBeforeReplacingThePDFReplace,
            ( ShellText.SaveProject, ConfirmationChoice.Save ), ( UiText.ReplacePdfWithoutSaving, ConfirmationChoice.Replace ) ) );

    public Task<ConfirmationChoice> RemoveSourceAsync( Window owner, string source, string consequence ) =>
        DialogViewWindow.ShowAsync<ConfirmationChoice>( owner, new ConfirmationDialog( "StudioRemoveSourceDialog", StudioClasses.ConfirmChangesDialog, UiText.Format( UiText.RemoveSourceTitle, source ), consequence,
            ( CompareWorkspaceText.RibbonRemoveSource, ConfirmationChoice.Discard ) ) );

    public Task<ConfirmationChoice> WorkspaceCollisionAsync( Window owner, string name ) =>
        DialogViewWindow.ShowAsync<ConfirmationChoice>( owner,
            new ConfirmationDialog( "StudioWorkspaceCollisionDialog", StudioClasses.ConfirmChangesDialog, ShellText.ImportWorkspaceCommand,
                UiText.Format( UiText.WorkspaceCollisionQuestion, name ),
                ( UiText.ReplaceWorkspace, ConfirmationChoice.Replace ), ( UiText.KeepBothWorkspaces, ConfirmationChoice.Save ) ) );
}
