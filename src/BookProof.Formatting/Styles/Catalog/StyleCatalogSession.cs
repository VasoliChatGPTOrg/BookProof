using Vipl.BookProof.StyleEngine.Localization;

namespace Vipl.BookProof.Formatting;

/// <summary>
/// The catalog maintenance an editing session offers. Each change is one undoable revision transaction that keeps the
/// valid drafts and refuses when the book changed meanwhile.
/// </summary>
public static class StyleCatalogSession
{
    extension( EditingSession session )
    {
        /// <summary>Deletes an unused user style.</summary>
        public Task DeleteStyleAsync( string id, CancellationToken ct = default )
            => EditAsync( session, book => StyleCatalogMaintenance.Delete( book, id ), ct );

        /// <summary>Renames a named style without changing its selector.</summary>
        public Task RenameStyleAsync( string id, string name, CancellationToken ct = default )
            => EditAsync( session, book => StyleCatalogMaintenance.Rename( book, id, name ), ct );

        /// <summary>Removes the approved unused styles.</summary>
        public Task RemoveUnusedStylesAsync( ImmutableArray<string> ids, bool acceptUncertain, CancellationToken ct = default )
            => EditAsync( session, book => StyleCatalogMaintenance.RemoveUnused( book, ids, acceptUncertain ), ct );
    }

    private static Task EditAsync( EditingSession session, Action<Book> edit, CancellationToken ct )
        => session.EditRevisionAsync( edit, StyleEngineErrors.TheDocumentChangedWhileApplyingTheStyleYourDrafts, ct );
}
