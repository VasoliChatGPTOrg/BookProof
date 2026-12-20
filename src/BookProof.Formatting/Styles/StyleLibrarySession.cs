using Vipl.BookProof.Projects.Localization;
using Vipl.BookProof.StyleEngine.Localization;

namespace Vipl.BookProof.Formatting;

/// <summary>
/// The changes the style library makes to an editing session: replacing and merging styles and importing a library.
/// Each change is one undoable revision transaction that keeps the valid drafts and refuses when the book changed
/// meanwhile; each preview changes nothing.
/// </summary>
public static class StyleLibrarySession
{
    extension( EditingSession session )
    {
        /// <summary>Lists the references a style replacement would change in the book or in one document, without changing anything.</summary>
        public StyleReplacementPreview PreviewStyleReplacement( string sourceId, string targetId, string? path )
            => StyleReplacement.Preview( Revision( session ), sourceId, targetId, path, DraftPaths( session ), session.ChangeVersion );

        /// <summary>Replaces the previewed references as one undoable transaction after checking that the book did not change since.</summary>
        public Task ReplaceStyleAsync( StyleReplacementPreview preview, CancellationToken ct = default )
        {
            return preview.Version == session.ChangeVersion
                ? EditAsync( session, book => StyleReplacement.Apply( book, preview ), ct )
                : throw new BookOperationRefusedException( StyleEngineErrors.StyleUpdateTargetChanged );
        }

        /// <summary>Groups of styles that define the same tag with the same properties.</summary>
        public ImmutableArray<ImmutableArray<NamedStyle>> StyleMergeCandidates() => StyleMerge.Candidates( Revision( session ) );

        /// <summary>Previews merging the chosen styles into the survivor across the book, without changing anything.</summary>
        public StyleMergePreview PreviewStyleMerge( string survivorId, IReadOnlyCollection<string> mergedIds )
            => StyleMerge.Preview( Revision( session ), survivorId, mergedIds, DraftPaths( session ), session.ChangeVersion );

        /// <summary>Merges the previewed styles as one undoable transaction after checking that the book did not change since.</summary>
        public Task MergeStylesAsync( StyleMergePreview preview, CancellationToken ct = default )
        {
            return preview.Version == session.ChangeVersion
                ? EditAsync( session, book => StyleMerge.Apply( book, preview ), ct )
                : throw new BookOperationRefusedException( StyleEngineErrors.StyleUpdateTargetChanged );
        }

        /// <summary>Compares a style library with the book's catalog without changing anything.</summary>
        public ImmutableArray<StyleImportEntry> PreviewStyleImport( StyleLibraryDocument library )
            => StyleLibraryImport.Preview( Revision( session ), library );

        /// <summary>Imports the chosen mapping as one undoable transaction and returns how many definitions it saved.</summary>
        public async Task<int> ImportStylesAsync( IReadOnlyList<( StyleImportEntry Entry, StyleImportAction Action )> mapping, CancellationToken ct = default )
        {
            var saved = 0;
            await EditAsync( session, book => saved = StyleLibraryImport.Apply( book, mapping ), ct );
            return saved;
        }
    }

    private static Book Revision( EditingSession session )
        => session.Project.After ?? throw new BookOperationRefusedException( ProjectsErrors.OpenARevisionEPUBFirst );

    private static IEnumerable<string> DraftPaths( EditingSession session )
        => session.Buffers
            .Where( buffer => buffer is { Side: BookSide.Revision, Modified: true } )
            .Select( buffer => buffer.Path );

    private static Task EditAsync( EditingSession session, Action<Book> edit, CancellationToken ct )
        => session.EditRevisionAsync( edit, StyleEngineErrors.TheDocumentChangedWhileApplyingTheStyleYourDrafts, ct );
}
