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
            await session.ReplaceRevisionAsync( async ( book, token ) =>
            {
                path = BookFiles.AddDocument( book, name, title, after );
                if ( EpubNavigationFiles.NavigationPath( book ) is { } navigation )
                {
                    await TableOfContents.InsertDocumentAsync( book, navigation, path, title.Trim(), after, token ).ConfigureAwait( false );
                }
                return EpubNavigationFiles.NcxPath( book ) is { } ncx
                    ? await NcxContents.InsertDocumentAsync( book, ncx, path, title.Trim(), after, "bookproof-chapter", token ).ConfigureAwait( false )
                    : book;
            },
                EpubNavigationErrors.TheFilesChangedBeforeTheOperationWasApplied,
                ct );
            return path!;
        }

        /// <summary>Renames a file and every reference to it as one undoable transaction; open documents follow the new path.</summary>
        public async Task<string> RenameResourceAsync( string path, string name, CancellationToken ct = default )
            => ( await session.MoveContentAsync( book => ResourceMove.Rename( path, BookFiles.Rename( book, path, name ) ), ct ) ).To.Path;

        /// <summary>Splits a spine document at a top-level block boundary into a new document after it, as one undoable transaction.</summary>
        public async Task<string> SplitDocumentAsync( string path, string expectedSource, int offset, string name, CancellationToken ct = default )
            => ( await session.MoveContentAsync( book => BookFiles.Split( book, path, expectedSource, offset, name ), ct ) ).To.Path;

        /// <summary>
        /// Joins the next document in reading order to a spine document as one undoable transaction; returns where its content is now.
        /// </summary>
        public Task<ResourceMove> MergeWithNextAsync( string path, CancellationToken ct = default )
            => session.MoveContentAsync( book => BookFiles.Merge( book, path ), ct );

        /// <summary>
        /// Moves the blocks that a selection touches to the document before (a negative <paramref name="direction"/>) or after theirs in
        /// reading order, as one undoable transaction; returns where they are now.
        /// </summary>
        public Task<ResourceMove> MoveBlocksAsync( string path, string expectedSource, int anchor, int active, int direction, CancellationToken ct = default )
            => session.MoveContentAsync( book => BookFiles.MoveBlocks( book, path, expectedSource, anchor, active, direction ), ct );

        /// <summary>Removes a file that nothing references as one undoable transaction.</summary>
        public Task RemoveResourceAsync( string path, CancellationToken ct = default ) => session.EditResourcesAsync( book =>
        {
            BookFiles.Remove( book, path );
            return null;
        }, EpubNavigationErrors.TheFilesChangedBeforeTheOperationWasApplied, ct );

        /// <summary>Moves a spine document earlier or later in reading order as one undoable transaction.</summary>
        public Task MoveInSpineAsync( string path, int offset, CancellationToken ct = default )
            => session.EditRevisionAsync( book => BookFiles.Move( book, path, offset ), EpubNavigationErrors.TheFilesChangedBeforeTheOperationWasApplied, ct );

        private async Task<ResourceMove> MoveContentAsync( Func<Book, ResourceMove> edit, CancellationToken ct )
            => ( await session.EditResourcesAsync( edit, EpubNavigationErrors.TheFilesChangedBeforeTheOperationWasApplied, ct ) )!;
    }
}
