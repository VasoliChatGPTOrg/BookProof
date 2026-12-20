using Vipl.BookProof.Projects.Localization;
using Vipl.BookProof.References.Localization;

namespace Vipl.BookProof.References;

public static class CitationProject
{
    extension( ReviewProject project )
    {
        public CitationLibrary Citations => project.Section<CitationLibrary>();
    }

    extension( EditingSession session )
    {
        public Task EditRevisionWithCitationsAsync( Func<Book, CancellationToken, Task<CitationLibrary?>> edit, string staleMessage, CancellationToken ct = default ) =>
            session.EditRevisionWithSectionAsync( edit, ValidateCitations, staleMessage, ct );

        /// <summary>Commits a library edit against the snapshot from which the caller prepared it.</summary>
        public void ChangeCitations( CitationLibrary expected, CitationLibrary updated )
        {
            ArgumentNullException.ThrowIfNull( updated );
            if ( !ReferenceEquals( expected, session.Project.Citations ) )
            {
                throw new BookOperationRefusedException( ReferencesErrors.CitationLibraryChanged );
            }
            updated.Validate();
            if ( expected.HasSameContent( updated ) )
                return;
            var revision = session.Project.After ?? throw new BookOperationRefusedException( ProjectsErrors.OpenARevisionFirst );
            if ( ChangedAnchors( expected, updated ).Any( anchor => session.FindBuffer( BookSide.Revision, anchor.Path )?.Modified == true ) )
            {
                throw new BookOperationRefusedException( ReferencesErrors.CitationAnchorDraftPending );
            }

            ValidateCitations( expected, updated, revision );
            session.ChangeSection( expected, updated, ReferencesErrors.CitationLibraryChanged );
        }

        /// <summary>
        /// Links the selected printed or OCR citation text to library records as one Undo step without changing its visible text. A block
        /// without an ID receives a new one in the same step; a pending draft of the resource is refused so the anchor matches the book.
        /// </summary>
        public async Task<CitationLinkTarget> LinkExistingCitationAsync( SourceBuffer buffer, int anchor, int active, ImmutableArray<CitationItem> items,
            CancellationToken ct = default )
        {
            session.RequireRevisionContent( buffer );
            if ( buffer.Modified )
            {
                throw new BookOperationRefusedException( ReferencesErrors.CitationAnchorDraftPending );
            }

            var library = session.Project.Citations;
            var target = CitationLinks.Describe( session.Project.After!, buffer.Path, buffer.Draft, anchor, active, ct );
            var linked = CitationLinks.Link( library, target, items );
            if ( target.NewId is null )
            {
                session.ChangeCitations( library, linked );
                return target;
            }

            await session.EditRevisionWithCitationsAsync( async ( book, token ) =>
                {
                    await book.ReplaceDocumentSourceAsync( buffer.Path, CitationLinks.GiveId( book.GetDocumentSource( buffer.Path ), target, token ), token ).ConfigureAwait( false );
                    return linked;
                },
                ReferencesErrors.CitationAnchorChanged,
                ct );
            return target;
        }
    }

    /// <summary>The updated library, after checking that every new or moved anchor resolves exactly where it was saved.</summary>
    private static CitationLibrary ValidateCitations( CitationLibrary expected, CitationLibrary updated, Book revision )
    {
        updated.Validate();
        var moved = ChangedAnchors( expected, updated ).Any( anchor => !CitationAnchors.ResolvesAsSaved( revision, anchor ) );
        return moved ? throw new BookOperationRefusedException( ReferencesErrors.CitationAnchorChanged ) : updated;
    }

    private static IEnumerable<CitationAnchor> ChangedAnchors( CitationLibrary expected, CitationLibrary updated )
    {
        var previous = expected.Occurrences.ToDictionary( citation => citation.Id );
        return updated.Occurrences
            .Where( occurrence => !previous.TryGetValue( occurrence.Id, out var existing ) || existing.Anchor != occurrence.Anchor )
            .Select( occurrence => occurrence.Anchor );
    }
}
