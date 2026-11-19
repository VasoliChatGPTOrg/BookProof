namespace BookProof.App.Dialogs;

/// <summary>Modal Save, Discard and Replace decisions that file and document commands ask before continuing.</summary>
internal interface IStudioChoices
{
    Task<ConfirmationChoice> UnsavedProjectAsync( Window owner );

    Task<ConfirmationChoice> CloseDocumentAsync( Window owner, DocumentLocation location );

    Task<ConfirmationChoice> ReplacePdfAsync( Window owner );
}
