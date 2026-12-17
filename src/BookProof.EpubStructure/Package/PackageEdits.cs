namespace Vipl.BookProof.EpubStructure;

/// <summary>Changes the EPUB package through the shared revision transaction and undo history.</summary>
public static class PackageEdits
{
    extension( EditingSession session )
    {
        /// <summary>Validates changed metadata against the profile in effect when the edit started.</summary>
        public Task EditMetadataAsync( MetadataForm form, CancellationToken ct = default )
        {
            var profile = session.Project.Profile;
            return session.EditRevisionAsync( book => PackageMetadata.Apply( book, form, profile ), EpubStructureErrors.TheMetadataChangedBeforeItWasApplied, ct );
        }

        /// <summary>Updates manifest items and dependent package references together.</summary>
        public Task EditManifestAsync( ManifestForm form, IReadOnlyList<ManifestItem> items, CancellationToken ct = default )
            => session.EditRevisionAsync( book => PackageManifest.Apply( book, form, items ), EpubStructureErrors.TheManifestChangedBeforeItWasApplied, ct );
    }
}
