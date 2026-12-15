namespace Vipl.BookProof.App.Dialogs;

/// <summary>Asks each decision through a themed confirmation dialog owned by the requesting window.</summary>
internal sealed class StudioChoices : IStudioChoices
{
    public Task<ConfirmationChoice> UnsavedProjectAsync( Window owner ) =>
        new ConfirmationDialog( "StudioUnsavedDialog", StudioClasses.ConfirmChangesDialog, ShellText.UnsavedProject,
            UiText.SaveTheCurrentProjectBeforeContinuingSaveIncludesAll,
            ( ControlsText.Save, ConfirmationChoice.Save ), ( UiText.Discard, ConfirmationChoice.Discard ) ).ShowDialog<ConfirmationChoice>( owner );

    public Task<ConfirmationChoice> CloseDocumentAsync( Window owner, DocumentLocation location ) =>
        new ConfirmationDialog( "StudioCloseDocumentDialog",
            StudioClasses.CloseDocumentDialog,
            UiText.CloseDocument,
            UiText.Format( UiText.ThisDocumentHasAnUnappliedDraftSaveProjectIncludes, UiText.Caption( location.Side ), location.Path ),
            ( UiText.SaveProjectThenClose, ConfirmationChoice.Save ),
            ( UiText.DiscardThisDraft, ConfirmationChoice.Discard ),
            fixedHeight: true ).ShowDialog<ConfirmationChoice>( owner );

    public Task<ConfirmationChoice> ReplacePdfAsync( Window owner ) =>
        new ConfirmationDialog( "StudioReplacePdfDialog", StudioClasses.ReplacePdfDialog, UiText.ReplaceSourcePDF,
            UiText.SaveTheCurrentProjectBeforeReplacingThePDFReplace,
            ( UiText.SaveProject, ConfirmationChoice.Save ), ( UiText.ReplacePdfWithoutSaving, ConfirmationChoice.Replace ) ).ShowDialog<ConfirmationChoice>( owner );

    public Task<ConfirmationChoice> RemoveSourceAsync( Window owner, string source, string consequence ) =>
        new ConfirmationDialog( "StudioRemoveSourceDialog", StudioClasses.ConfirmChangesDialog, UiText.Format( UiText.RemoveSourceTitle, source ), consequence,
            ( UiText.RibbonRemoveSource, ConfirmationChoice.Discard ) ).ShowDialog<ConfirmationChoice>( owner );

    public Task<ConfirmationChoice> WorkspaceCollisionAsync( Window owner, string name ) =>
        new ConfirmationDialog( "StudioWorkspaceCollisionDialog", StudioClasses.ConfirmChangesDialog, UiText.ImportWorkspaceCommand,
            UiText.Format( UiText.WorkspaceCollisionQuestion, name ),
            ( UiText.ReplaceWorkspace, ConfirmationChoice.Replace ), ( UiText.KeepBothWorkspaces, ConfirmationChoice.Save ) ).ShowDialog<ConfirmationChoice>( owner );
}
