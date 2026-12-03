namespace Vipl.BookProof.Core;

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

    /// <summary>Applies manifest ID, media type and property edits with their dependent package references as one undoable transaction.</summary>
    public Task EditManifestAsync( ManifestForm form, IReadOnlyList<ManifestItem> items, CancellationToken ct = default ) => RevisionTransactionAsync( ( book, _ ) =>
    {
        PackageManifest.Apply( book, form, items );
        return Task.CompletedTask;
    },
        ErrorText.TheManifestChangedBeforeItWasApplied,
        ct );
}
