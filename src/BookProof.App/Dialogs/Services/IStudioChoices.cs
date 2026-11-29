namespace BookProof.App.Dialogs;

/// <summary>Modal Save, Discard and Replace decisions that file and document commands ask before continuing.</summary>
internal interface IStudioChoices
{
    Task<ConfirmationChoice> UnsavedProjectAsync( Window owner );

    Task<ConfirmationChoice> CloseDocumentAsync( Window owner, DocumentLocation location );

    Task<ConfirmationChoice> ReplacePdfAsync( Window owner );

    /// <summary>Confirms detaching a source from the project; the file it came from is never touched.</summary>
    Task<ConfirmationChoice> RemoveSourceAsync( Window owner, string source, string consequence );
}
