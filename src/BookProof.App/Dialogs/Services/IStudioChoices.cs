namespace Vipl.BookProof.App.Dialogs;

/// <summary>Modal Save, Discard and Replace decisions that file and document commands ask before continuing.</summary>
internal interface IStudioChoices
{
    Task<ConfirmationChoice> UnsavedProjectAsync( Window owner );

    Task<ConfirmationChoice> CloseDocumentAsync( Window owner, DocumentLocation location );

    Task<ConfirmationChoice> ReplacePdfAsync( Window owner );

    /// <summary>Confirms detaching a source from the project; the file it came from is never touched.</summary>
    Task<ConfirmationChoice> RemoveSourceAsync( Window owner, string source, string consequence );

    /// <summary>Asks what an imported workspace does to the kept one it collides with: Replace it, or Save both.</summary>
    Task<ConfirmationChoice> WorkspaceCollisionAsync( Window owner, string name );
}
