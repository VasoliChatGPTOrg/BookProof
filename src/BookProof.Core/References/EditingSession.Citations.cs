namespace Vipl.BookProof.Core;

public sealed partial class EditingSession
{
    /// <summary>Commits a library edit against the snapshot from which the caller prepared it.</summary>
    public void ChangeCitations( CitationLibrary expected, CitationLibrary updated )
    {
        ArgumentNullException.ThrowIfNull( updated );
        if ( !ReferenceEquals( expected, Project.Citations ) )
        {
            throw new BookOperationRefusedException( ErrorText.CitationLibraryChanged );
        }
        updated.Validate();
        if ( expected.HasSameContent( updated ) )
            return;
        var revision = Project.After ?? throw new BookOperationRefusedException( ErrorText.OpenARevisionFirst );
        if ( ChangedAnchors( expected, updated ).Any( anchor => FindBuffer( BookSide.Revision, anchor.Path )?.Modified == true ) )
        {
            throw new BookOperationRefusedException( ErrorText.CitationAnchorDraftPending );
        }

        ValidateCitations( expected, updated, revision );
        _history.Push( CaptureCitations( revision, CancellationToken.None ) );
        Project.ReplaceCitations( updated );
        Touch();
    }

    /// <summary>
    /// Links the selected printed or OCR citation text to library records as one Undo step without changing its visible text. A block
    /// without an ID receives a new one in the same step; a pending draft of the resource is refused so the anchor matches the book.
    /// </summary>
    public async Task<CitationLinkTarget> LinkExistingCitationAsync( SourceBuffer buffer, int anchor, int active, ImmutableArray<CitationItem> items,
        CancellationToken ct = default )
    {
        RequireRevisionContent( buffer );
        if ( buffer.Modified )
        {
            throw new BookOperationRefusedException( ErrorText.CitationAnchorDraftPending );
        }

        var library = Project.Citations;
        var target = CitationLinks.Describe( Project.After!, buffer.Path, buffer.Draft, anchor, active, ct );
        var linked = CitationLinks.Link( library, target, items );
        if ( target.NewId is null )
        {
            ChangeCitations( library, linked );
            return target;
        }

        await RevisionTransactionAsync( async ( book, token ) =>
            {
                await book.ReplaceDocumentSourceAsync( buffer.Path, CitationLinks.GiveId( book.GetDocumentSource( buffer.Path ), target, token ), token ).ConfigureAwait( false );
                return new RevisionEdit( book, [], Citations: linked );
            },
            ErrorText.CitationAnchorChanged,
            ct );
        return target;
    }

    /// <summary>
    /// Inserts a citation rendered from library records at the caret, or in place of the selection when the reader chose to replace it, and
    /// records it as a generated citation with its own identity and element ID, in one Undo step. It renders in the project style and
    /// locale of <paramref name="expected"/>, as Refresh (#394) does. A valid draft of any resource is kept
    /// as its own preceding checkpoint; a changed draft, library or revision refuses the insertion instead of placing it elsewhere.
    /// </summary>
    public async Task<SourceStructureResult> InsertCitationAsync( SourceBuffer buffer, int anchor, int active, CitationPlacement placement,
        ImmutableArray<CitationItem> items, CitationLibrary expected, CancellationToken ct = default )
    {
        RequireRevisionContent( buffer );
        if ( !ReferenceEquals( expected, Project.Citations ) )
        {
            throw new BookOperationRefusedException( ErrorText.CitationLibraryChanged );
        }

        var ( source, path, profile ) = ( buffer.Draft, buffer.Path, Project.Profile );
        SourceStructureResult? result = null;
        await RevisionTransactionAsync( async ( book, token ) =>
        {
            if ( book.GetDocumentSource( path ) != source )
            {
                throw new BookOperationRefusedException( ErrorText.TheSourceSelectionIsOutOfDate );
            }

            var plan = CitationInsertion.Describe( expected, book, path, source, anchor, active, token ).Apply( placement, items, profile, token );
            var findings = EditConformance.Findings( book, profile, token );
            await book.ReplaceDocumentSourceAsync( path, plan.Source, token ).ConfigureAwait( false );
            EditConformance.ThrowIfIntroduced( findings, book, profile, token );
            result = plan.Result;
            return new RevisionEdit( book, [], Citations: plan.Library );
        },
            ErrorText.TheSourceSelectionIsOutOfDate,
            ct ).ConfigureAwait( false );
        return result ?? throw new InvalidOperationException( ErrorText.TheSourceSelectionIsOutOfDate );
    }

    /// <summary>
    /// Why a previewed refresh cannot be applied now, or null when it can: the revision, the library or a document changed since the
    /// preview, a draft is invalid, a document the refresh rewrites has a pending draft, or the profile does not allow the footnotes the
    /// refresh moves citations into.
    /// </summary>
    public string? CitationRefreshRefusal( CitationRefreshPlan plan )
    {
        ArgumentNullException.ThrowIfNull( plan );
        if ( Project.After is null )
            return ErrorText.OpenARevisionFirst;
        if ( !ReferenceEquals( plan.Library, Project.Citations ) )
            return ErrorText.CitationLibraryChanged;
        if ( !plan.Revision.MatchesCurrent( Project.After ) )
            return ErrorText.CitationRefreshOutOfDate;
        if ( DraftPolicy.RevisionChangeBlocked( Buffers ) is { } blocked )
            return blocked;
        if ( plan.Changes.Any( change => change.Target == CitationRefreshTarget.MovedIntoNote ) && !CitationNotes.Allows( Project.Profile ) )
            return ErrorText.ActiveProfileDisallowsCitationNote;
        return plan.Paths.FirstOrDefault( path => FindBuffer( BookSide.Revision, path )?.Modified == true ) is { } drafted
            ? ErrorText.Format( ErrorText.CitationRefreshDraftPending, drafted )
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
        if ( CitationRefreshRefusal( plan ) is { } refusal )
        {
            throw new BookOperationRefusedException( refusal );
        }
        if ( plan.Changes.IsEmpty )
            return;

        var profile = Project.Profile;
        await RevisionTransactionAsync( async ( book, token ) =>
        {
            if ( !CitationRefresh.Prepare( plan.Library, book, token ).Commits( plan ) )
            {
                throw new BookOperationRefusedException( ErrorText.CitationRefreshOutOfDate );
            }

            var findings = EditConformance.Findings( book, profile, token );
            foreach ( var document in plan.Documents )
            {
                await book.ReplaceDocumentSourceAsync( document.Path, document.After, token ).ConfigureAwait( false );
            }
            EditConformance.ThrowIfIntroduced( findings, book, profile, token );
            return new RevisionEdit( book, [], Citations: ReferenceEquals( plan.Updated, plan.Library ) ? null : plan.Updated );
        },
            ErrorText.CitationRefreshOutOfDate,
            ct ).ConfigureAwait( false );
    }

    /// <summary>Finds a generated bibliography in a valid, pending spine draft. At the caret the insertion checks its own document.</summary>
    public Task<string?> FindBibliographyInDraftsAsync( string? caretDocument, CancellationToken ct = default )
    {
        var revision = Project.After;
        if ( revision is null )
            return Task.FromResult<string?>( null );

        var drafts = SpineDrafts( revision )
            .Where( buffer => buffer.Path != caretDocument )
            .Select( buffer => new TextResourceEdit( buffer.Path, buffer.Draft ) )
            .ToArray();
        return Task.Run( () => drafts.FirstOrDefault( draft => BibliographyGeneration.ContainsGeneratedSection( draft.Source, ct ) )?.Path, ct );
    }

    /// <summary>
    /// Reads citations for a draft-only edit at the caret. Valid spine drafts supply the text, while an invalid chapter
    /// keeps its committed text. Unlike whole-book placement this neither commits drafts nor stages package metadata.
    /// </summary>
    public Task<CitationScope> CollectDraftCitationsAsync( CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        var revision = Project.After ?? throw new BookOperationRefusedException( ErrorText.OpenARevisionEPUBFirst );
        var library = Project.Citations;
        var drafts = SpineDrafts( revision ).ToArray();
        foreach ( var draft in drafts )
        {
            if ( draft.Baseline != revision.GetDocumentSource( draft.Path ) )
            {
                throw new BookOperationRefusedException( DraftPolicy.Conflict( draft.Path ) );
            }
        }
        var edits = drafts.Select( draft => new TextResourceEdit( draft.Path, draft.Draft ) ).ToArray();
        var snapshot = edits.Length == 0 ? null : BookSnapshot.Capture( revision, ct );
        return Task.Run( async () =>
        {
            if ( snapshot is null )
                return CitationScope.Collect( library, revision, ct );

            var copy = await snapshot.RestoreAsync( ct ).ConfigureAwait( false );
            var staged = await copy.ApplyTextSourcesAsync( edits, ct ).ConfigureAwait( false );
            return CitationScope.Collect( library, staged, ct );
        },
            ct );
    }

    private IEnumerable<SourceBuffer> SpineDrafts( Book revision ) => Buffers
        .Where( buffer => buffer is { Side: BookSide.Revision, Modified: true, Error: null } )
        .Where( buffer => revision.Documents.Any( document => document.Path == buffer.Path ) );

    /// <summary>Checks citations and any existing bibliography on the same effective revision that placement would use.</summary>
    public Task<( CitationScope Scope, string? Existing )> InspectBibliographyPlacementAsync( CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        var revision = Project.After ?? throw new BookOperationRefusedException( ErrorText.OpenARevisionEPUBFirst );
        var library = Project.Citations;
        var profile = Project.Profile;
        var drafts = CaptureRevisionDrafts( revision );
        var snapshot = drafts.IsEmpty ? null : BookSnapshot.Capture( revision, ct );
        return Task.Run( async () =>
        {
            var staged = snapshot is null ? revision : await StageRevisionDraftsAsync( snapshot, drafts, profile, ct ).ConfigureAwait( false );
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

        var profile = Project.Profile;
        string? path = null;
        await RevisionTransactionAsync( async ( book, token ) =>
            {
                var findings = EditConformance.Findings( book, profile, token );
                var placed = await BibliographyGeneration.PlaceAsync( book, bibliography, placement, token ).ConfigureAwait( false );
                path = placed.Path;
                EditConformance.ThrowIfIntroduced( findings, placed.Book, profile, token );
                return placed.Book;
            },
            ErrorText.TheFilesChangedBeforeTheOperationWasApplied,
            ct ).ConfigureAwait( false );
        return path!;
    }

    /// <summary>The updated library, after checking that every new or moved anchor resolves exactly where it was saved.</summary>
    private static CitationLibrary ValidateCitations( CitationLibrary expected, CitationLibrary updated, Book revision )
    {
        updated.Validate();
        var moved = ChangedAnchors( expected, updated ).Any( anchor => !CitationAnchors.ResolvesAsSaved( revision, anchor ) );
        return moved ? throw new BookOperationRefusedException( ErrorText.CitationAnchorChanged ) : updated;
    }

    private static IEnumerable<CitationAnchor> ChangedAnchors( CitationLibrary expected, CitationLibrary updated )
    {
        var previous = expected.Occurrences.ToDictionary( citation => citation.Id );
        return updated.Occurrences
            .Where( occurrence => !previous.TryGetValue( occurrence.Id, out var existing ) || existing.Anchor != occurrence.Anchor )
            .Select( occurrence => occurrence.Anchor );
    }

    private Snapshot CaptureCitations( Book revision, CancellationToken ct ) =>
        Capture( revision, ct ) with
        {
            Citations = Project.Citations,
            CitationOnly = true
        };
}
