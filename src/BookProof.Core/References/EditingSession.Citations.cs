namespace BookProof.Core;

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
        var previous = expected.Occurrences.ToDictionary( citation => citation.Id );
        foreach ( var occurrence in updated.Occurrences )
        {
            if ( previous.TryGetValue( occurrence.Id, out var existing ) && existing.Anchor == occurrence.Anchor )
                continue;
            var anchor = occurrence.Anchor;
            if ( FindBuffer( BookSide.Revision, anchor.Path )?.Modified == true )
            {
                throw new BookOperationRefusedException( ErrorText.CitationAnchorDraftPending );
            }
            var resolved = CitationAnchors.Resolve( revision, anchor );
            if ( resolved.Status != CitationAnchorStatus.Resolved || resolved.Path != anchor.Path || resolved.Start != anchor.Start )
            {
                throw new BookOperationRefusedException( ErrorText.CitationAnchorChanged );
            }
        }

        _history.Push( CaptureCitations( revision, default ) );
        Project.ReplaceCitations( updated );
        Touch();
    }

    private Snapshot CaptureCitations( Book revision, CancellationToken ct ) =>
        Capture( revision, ct ) with
        {
            Citations = Project.Citations,
            CitationOnly = true
        };
}
