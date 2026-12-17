using Vipl.BookProof.EpubNavigation.Localization;

namespace Vipl.BookProof.EpubNavigation;

/// <summary>EPUB resource edits use the same staged revision and history as changes to open documents.</summary>
public static class ResourceEdits
{
    extension( EditingSession session )
    {
        /// <summary>Adds an XHTML document after <paramref name="after"/> in the spine as one undoable transaction; returns its path.</summary>
        public async Task<string> AddDocumentAsync( string name, string title, string? after, CancellationToken ct = default )
        {
            string? path = null;
            await session.EditRevisionAsync( book => path = BookFiles.AddDocument( book, name, title, after ),
                EpubNavigationErrors.TheFilesChangedBeforeTheOperationWasApplied,
                ct );
            return path!;
        }

        /// <summary>Renames a file and every reference to it as one undoable transaction; open documents follow the new path.</summary>
        public async Task<string> RenameResourceAsync( string path, string name, CancellationToken ct = default )
            => ( await session.EditResourcePathAsync( path, book => BookFiles.Rename( book, path, name ), EpubNavigationErrors.TheFilesChangedBeforeTheOperationWasApplied, ct ) )!;

        /// <summary>Splits a spine document at a top-level block boundary into a new document after it, as one undoable transaction.</summary>
        public async Task<string> SplitDocumentAsync( string path, string expectedSource, int offset, string name, CancellationToken ct = default )
            => ( await session.EditResourcePathAsync( path, book => BookFiles.Split( book, path, expectedSource, offset, name ),
                EpubNavigationErrors.TheFilesChangedBeforeTheOperationWasApplied, ct ) )!;

        /// <summary>Removes a file that nothing references as one undoable transaction.</summary>
        public Task RemoveResourceAsync( string path, CancellationToken ct = default ) => session.EditResourcePathAsync( path,
            book =>
            {
                BookFiles.Remove( book, path );
                return null;
            },
            EpubNavigationErrors.TheFilesChangedBeforeTheOperationWasApplied,
            ct );

        /// <summary>Moves a spine document earlier or later in reading order as one undoable transaction.</summary>
        public Task MoveInSpineAsync( string path, int offset, CancellationToken ct = default )
            => session.EditRevisionAsync( book => BookFiles.Move( book, path, offset ), EpubNavigationErrors.TheFilesChangedBeforeTheOperationWasApplied, ct );
    }
}
