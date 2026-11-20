namespace BookProof.Core;

public sealed partial class EditingSession
{
    /// <summary>Rebuilds the table of contents from <paramref name="form"/> as one undoable revision transaction.</summary>
    public Task EditTableOfContentsAsync( TocForm form, CancellationToken ct = default )
        => RevisionTransactionAsync( ( book, token ) => TableOfContents.ApplyAsync( book, form, token ), ErrorText.TheTableOfContentsChangedBeforeItWasApplied, ct );
}
