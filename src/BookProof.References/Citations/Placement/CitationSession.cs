using Vipl.BookProof.EpubNavigation.Localization;
using Vipl.BookProof.Projects.Localization;
using Vipl.BookProof.References.Localization;
using Vipl.BookProof.SourceModel.Localization;

namespace Vipl.BookProof.References;

/// <summary>
/// The citation and bibliography edits an editing session offers. Each change is one undoable revision transaction
/// that keeps the valid drafts and refuses when the book, the library or a draft changed meanwhile.
/// </summary>
public static class CitationSession
{
    extension( EditingSession session )
    {
        /// <summary>
        /// Inserts a citation rendered from library records at the caret, or in place of the selection when the reader chose to replace it, and
        /// records it as a generated citation with its own identity and element ID, in one Undo step. It renders in the project style and
        /// locale of <paramref name="expected"/>, as Refresh (#394) does. A valid draft of any resource is kept
        /// as its own preceding checkpoint; a changed draft, library or revision refuses the insertion instead of placing it elsewhere.
        /// </summary>
        public async Task<SourceStructureResult> InsertCitationAsync( SourceBuffer buffer, int anchor, int active, CitationPlacement placement,
            ImmutableArray<CitationItem> items, CitationLibrary expected, CancellationToken ct = default )
        {
            session.RequireRevisionContent( buffer );
            if ( !ReferenceEquals( expected, session.Project.Citations ) )
            {
                throw new BookOperationRefusedException( ReferencesErrors.CitationLibraryChanged );
            }

            var ( source, path, profile ) = ( buffer.Draft, buffer.Path, session.Project.Profile );
            SourceStructureResult? result = null;
            await session.EditRevisionWithCitationsAsync( async ( book, token ) =>
            {
                if ( book.GetDocumentSource( path ) != source )
                {
                    throw new BookOperationRefusedException( SourceModelErrors.TheSourceSelectionIsOutOfDate );
                }

                var plan = CitationInsertion.Describe( expected, book, path, source, anchor, active, token ).Apply( placement, items, profile, token );
                var findings = EditConformance.Findings( book, profile, token );
                await book.ReplaceDocumentSourceAsync( path, plan.Source, token ).ConfigureAwait( false );
                EditConformance.ThrowIfIntroduced( findings, book, profile, token );
                result = plan.Result;
                return plan.Library;
            },
                SourceModelErrors.TheSourceSelectionIsOutOfDate,
                ct ).ConfigureAwait( false );
            return result ?? throw new InvalidOperationException( SourceModelErrors.TheSourceSelectionIsOutOfDate );
        }

        /// <summary>
        /// Why a previewed refresh cannot be applied now, or null when it can: the revision, the library or a document changed since the
        /// preview, a draft is invalid, a document the refresh rewrites has a pending draft, or the profile does not allow the footnotes the
        /// refresh moves citations into.
        /// </summary>
        public string? CitationRefreshRefusal( CitationRefreshPlan plan )
        {
            ArgumentNullException.ThrowIfNull( plan );
            if ( session.Project.After is null )
                return ProjectsErrors.OpenARevisionFirst;
            if ( !ReferenceEquals( plan.Library, session.Project.Citations ) )
                return ReferencesErrors.CitationLibraryChanged;
            if ( !plan.Revision.MatchesCurrent( session.Project.After ) )
                return ReferenceUiText.CitationRefreshOutOfDate;
            if ( DraftPolicy.RevisionChangeBlocked( session.Buffers ) is { } blocked )
                return blocked;
            if ( plan.Changes.Any( change => change.Target == CitationRefreshTarget.MovedIntoNote ) && !CitationNotes.Allows( session.Project.Profile ) )
                return ReferenceUiText.ActiveProfileDisallowsCitationNote;
            return plan.Paths.FirstOrDefault( path => session.FindBuffer( BookSide.Revision, path )?.Modified == true ) is { } drafted
                ? ReferenceUiText.Format( ReferenceUiText.CitationRefreshDraftPending, drafted )
                : null;
        }

        /// <summary>
        /// Applies a previewed refresh (#394) as one Undo step: the re-rendered generated citations, the refreshed generated bibliography
        /// and the library with their anchors. The refresh is prepared again on the book as it will be committed, with any valid pending
        /// draft of another document as its own preceding checkpoint, and refused unless it commits exactly what was previewed. A plan
        /// without changes commits nothing.
        /// </summary>
        public async Task RefreshCitationsAsync( CitationRefreshPlan plan, CancellationToken ct = default )
        {
            if ( session.CitationRefreshRefusal( plan ) is { } refusal )
            {
                throw new BookOperationRefusedException( refusal );
            }
            if ( plan.Changes.IsEmpty )
                return;

            var profile = session.Project.Profile;
            await session.EditRevisionWithCitationsAsync( async ( book, token ) =>
            {
                if ( !CitationRefresh.Prepare( plan.Library, book, token ).Commits( plan ) )
                {
                    throw new BookOperationRefusedException( ReferenceUiText.CitationRefreshOutOfDate );
                }

                var findings = EditConformance.Findings( book, profile, token );
                foreach ( var document in plan.Documents )
                {
                    await book.ReplaceDocumentSourceAsync( document.Path, document.After, token ).ConfigureAwait( false );
                }
                EditConformance.ThrowIfIntroduced( findings, book, profile, token );
                return ReferenceEquals( plan.Updated, plan.Library ) ? null : plan.Updated;
            },
                ReferenceUiText.CitationRefreshOutOfDate,
                ct ).ConfigureAwait( false );
        }

        /// <summary>Finds a generated bibliography in a valid, pending spine draft. At the caret the insertion checks its own document.</summary>
        public Task<string?> FindBibliographyInDraftsAsync( string? caretDocument, CancellationToken ct = default )
        {
            var revision = session.Project.After;
            if ( revision is null )
                return Task.FromResult<string?>( null );

            var drafts = SpineDrafts( session, revision )
                .Where( buffer => buffer.Path != caretDocument )
                .Select( buffer => ( buffer.Path, Source: buffer.Draft ) )
                .ToArray();
            return Task.Run<string?>( () => drafts.FirstOrDefault( draft => BibliographyGeneration.ContainsGeneratedSection( draft.Source, ct ) ).Path, ct );
        }

        /// <summary>
        /// Reads citations for a draft-only edit at the caret. Valid spine drafts supply the text, while an invalid chapter
        /// keeps its committed text. Unlike whole-book placement this neither commits drafts nor stages package metadata.
        /// </summary>
        public Task<CitationScope> CollectDraftCitationsAsync( CancellationToken ct = default )
        {
            ct.ThrowIfCancellationRequested();
            var revision = session.Project.After ?? throw new BookOperationRefusedException( ProjectsErrors.OpenARevisionEPUBFirst );
            var library = session.Project.Citations;
            var drafts = SpineDrafts( session, revision ).ToArray();
            foreach ( var draft in drafts )
            {
                if ( draft.Baseline != revision.GetDocumentSource( draft.Path ) )
                {
                    throw new BookOperationRefusedException( DraftPolicy.Conflict( draft.Path ) );
                }
            }

            var staging = session.StageRevisionSourcesAsync( [ .. drafts.Select( draft => ( draft.Path, draft.Draft ) ) ], ct );
            return Task.Run( async () => CitationScope.Collect( library, await staging.ConfigureAwait( false ), ct ), ct );
        }

        /// <summary>Checks citations and any existing bibliography on the same effective revision that placement would use.</summary>
        public Task<( CitationScope Scope, string? Existing )> InspectBibliographyPlacementAsync( CancellationToken ct = default )
        {
            var library = session.Project.Citations;
            var staging = session.StageRevisionAsync( ct );
            return Task.Run( async () =>
            {
                var staged = await staging.ConfigureAwait( false );
                return ( CitationScope.Collect( library, staged, ct ), BibliographyGeneration.GeneratedIn( staged, ct ) );
            },
                ct );
        }

        /// <summary>
        /// Places a prepared bibliography at the end of the book or in its own document (#392) as one Undo step, with any valid pending
        /// draft as its own preceding checkpoint; returns the path of the document that holds it. The citation library is not changed, and
        /// a book that already holds the generated bibliography is refused.
        /// </summary>
        public async Task<string> PlaceBibliographyAsync( GeneratedBibliography bibliography, BibliographyPlacement placement, CancellationToken ct = default )
        {
            ArgumentNullException.ThrowIfNull( bibliography );
            if ( placement is not ( BibliographyPlacement.EndOfBook or BibliographyPlacement.OwnDocument ) )
            {
                throw new ArgumentOutOfRangeException( nameof( placement ), placement, null );
            }

            var profile = session.Project.Profile;
            string? path = null;
            await session.ReplaceRevisionAsync( async ( book, token ) =>
                {
                    var findings = EditConformance.Findings( book, profile, token );
                    var placed = await BibliographyGeneration.PlaceAsync( book, bibliography, placement, token ).ConfigureAwait( false );
                    path = placed.Path;
                    EditConformance.ThrowIfIntroduced( findings, placed.Book, profile, token );
                    return placed.Book;
                },
                EpubNavigationErrors.TheFilesChangedBeforeTheOperationWasApplied,
                ct ).ConfigureAwait( false );
            return path!;
        }
    }

    private static IEnumerable<SourceBuffer> SpineDrafts( EditingSession session, Book revision ) => session.Buffers
        .Where( buffer => buffer is { Side: BookSide.Revision, Modified: true, Error: null } )
        .Where( buffer => revision.Documents.Any( document => document.Path == buffer.Path ) );
}
