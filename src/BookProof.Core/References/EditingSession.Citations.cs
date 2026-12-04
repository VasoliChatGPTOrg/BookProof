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
        foreach ( var anchor in ChangedAnchors( expected, updated ) )
        {
            if ( FindBuffer( BookSide.Revision, anchor.Path )?.Modified == true )
            {
                throw new BookOperationRefusedException( ErrorText.CitationAnchorDraftPending );
            }
        }

        ValidateCitations( expected, updated, revision );
        _history.Push( CaptureCitations( revision, default ) );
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
    /// records it as a generated citation with its own identity and element ID, in one Undo step. A valid draft of any resource is kept
    /// as its own preceding checkpoint; a changed draft, library or revision refuses the insertion instead of placing it elsewhere.
    /// </summary>
    public async Task<SourceStructureResult> InsertCitationAsync( SourceBuffer buffer, int anchor, int active, CitationPlacement placement,
        ImmutableArray<CitationItem> items, CitationLibrary expected, CslStyle style, CancellationToken ct = default )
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

            var plan = CitationInsertion.Describe( expected, book, style, path, source, anchor, active, token ).Apply( placement, items, profile, token );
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

    /// <summary>The updated library, after checking that every new or moved anchor resolves exactly where it was saved.</summary>
    private static CitationLibrary ValidateCitations( CitationLibrary expected, CitationLibrary updated, Book revision )
    {
        updated.Validate();
        foreach ( var anchor in ChangedAnchors( expected, updated ) )
        {
            var resolved = CitationAnchors.Resolve( revision, anchor );
            if ( resolved.Status != CitationAnchorStatus.Resolved || resolved.Path != anchor.Path || resolved.Start != anchor.Start )
            {
                throw new BookOperationRefusedException( ErrorText.CitationAnchorChanged );
            }
        }

        return updated;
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
