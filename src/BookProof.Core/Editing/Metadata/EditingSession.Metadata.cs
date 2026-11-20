namespace BookProof.Core;

public sealed partial class EditingSession
{
    /// <summary>Writes the changed package metadata values as one undoable revision transaction.</summary>
    public Task EditMetadataAsync( MetadataForm form, CancellationToken ct = default )
    {
        var profile = Project.Profile;
        return RevisionTransactionAsync( ( book, _ ) =>
        {
            PackageMetadata.Apply( book, form, profile );
            return Task.CompletedTask;
        },
            ErrorText.TheMetadataChangedBeforeItWasApplied,
            ct );
    }
}
