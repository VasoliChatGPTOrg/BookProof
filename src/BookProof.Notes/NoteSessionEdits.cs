using Vipl.BookProof.Notes.Localization;

namespace Vipl.BookProof.Notes;

/// <summary>Stages reciprocal note and index edits through the shared undoable revision transaction.</summary>
public static class NoteSessionEdits
{
    extension( EditingSession session )
    {
        /// <summary>Commits reciprocal note links and bodies atomically, keeping valid preceding drafts as their own checkpoint.</summary>
        public async Task<SourceStructureResult> EditFootnoteAsync( SourceBuffer buffer, int anchor, int active, FootnoteEdit edit, CancellationToken ct = default )
        {
            session.RequireRevisionContent( buffer );
            var profile = session.Project.Profile;
            return await FootnoteTransactionAsync( session, ( catalog, token ) => SourceFootnotes.Apply( catalog, buffer.Path, anchor, active, edit, profile, token ), ct );
        }

        /// <summary>Inserts a reference at the caret and a new endnote with its backlink in <paramref name="notesPath"/> as one Undo step.</summary>
        public Task<SourceStructureResult> InsertEndnoteAsync( SourceBuffer buffer, int anchor, int active, FootnoteEdit edit, string notesPath, CancellationToken ct = default )
        {
            session.RequireRevisionContent( buffer );
            var profile = session.Project.Profile;
            return FootnoteTransactionAsync( session, ( catalog, token ) => SourceFootnotes.CreateEndnote( catalog, buffer.Path, anchor, active, edit, notesPath, profile, token ), ct );
        }

        /// <summary>Marks the selected term as an index occurrence and adds its locator to the book's index as one Undo step.</summary>
        public Task<SourceStructureResult> AddIndexEntryAsync( SourceBuffer buffer, int anchor, int active, string term, CancellationToken ct = default )
        {
            session.RequireRevisionContent( buffer );
            var profile = session.Project.Profile;
            return FootnoteTransactionAsync( session, ( catalog, token ) => SourceIndex.Apply( catalog, buffer.Path, anchor, active, term, profile, token ), ct );
        }

        /// <summary>Rebuilds the book's index from its marked occurrences as one Undo step.</summary>
        public Task<SourceStructureResult> RegenerateIndexAsync( SourceBuffer buffer, int anchor, int active, string? language, CancellationToken ct = default )
        {
            session.RequireRevisionContent( buffer );
            var profile = session.Project.Profile;
            return FootnoteTransactionAsync( session, ( catalog, token ) => SourceIndex.Regenerate( catalog, buffer.Path, anchor, active, language, profile, token ), ct );
        }

        /// <summary>Removes the note reference at the range and its returning backlinks, and the body with its last reference, as one Undo step.</summary>
        public Task<SourceStructureResult> RemoveFootnoteAsync( SourceBuffer buffer, int anchor, int active, CancellationToken ct = default )
        {
            session.RequireRevisionContent( buffer );
            return FootnoteTransactionAsync( session, ( catalog, token ) => SourceFootnotes.Remove( catalog, buffer.Path, anchor, active, token ), ct );
        }

        /// <summary>Renumbers the numbered note references and their backlinks in reading order as one Undo step; returns the changed documents.</summary>
        public async Task<int> RenumberFootnotesAsync( IReadOnlySet<string> excluded, CancellationToken ct = default )
        {
            var changed = 0;
            await session.EditRevisionAsync( async ( book, token ) =>
                {
                    var documents = FootnoteNumbering.Renumber( FootnoteCatalog.Capture( book ), excluded, token );
                    foreach ( var document in documents )
                    {
                        await book.ReplaceDocumentSourceAsync( document.Path, document.Source, token ).ConfigureAwait( false );
                    }

                    changed = documents.Count;
                },
                NotesErrors.FootnoteContextChanged,
                ct );
            return changed;
        }
    }

    private static async Task<SourceStructureResult> FootnoteTransactionAsync( EditingSession session,
        Func<FootnoteCatalog, CancellationToken, FootnoteChanges> plan, CancellationToken ct )
    {
        SourceStructureResult? result = null;
        await session.EditRevisionAsync( async ( book, token ) =>
            {
                var changes = plan( FootnoteCatalog.Capture( book ), token );
                foreach ( var document in changes.Documents )
                {
                    if ( book.GetDocumentSource( document.Path ) != document.Source )
                    {
                        await book.ReplaceDocumentSourceAsync( document.Path, document.Source, token ).ConfigureAwait( false );
                    }
                }
                result = changes.Active;
            },
            NotesErrors.FootnoteContextChanged,
            ct );
        return result ?? throw new InvalidOperationException( NotesErrors.FootnoteContextChanged );
    }
}
