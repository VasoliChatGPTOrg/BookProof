namespace Vipl.BookProof.Core;

public sealed partial class EditingSession
{
    /// <summary>
    /// Commits a reference system edit (#606) against the snapshot from which the caller prepared it, as one Undo step that keeps
    /// pending drafts. A stale snapshot is refused; a new or moved anchor must match committed revision XHTML exactly and cannot target a
    /// document with a pending draft. An identical replacement records nothing.
    /// </summary>
    public void ChangeReferences( ReferenceSystemLibrary expected, ReferenceSystemLibrary updated )
    {
        ArgumentNullException.ThrowIfNull( updated );
        if ( !ReferenceEquals( expected, Project.References ) )
        {
            throw new BookOperationRefusedException( ErrorText.ReferenceSystemsChanged );
        }

        updated.Validate();
        if ( expected.Equals( updated ) )
            return;

        var revision = Project.After ?? throw new BookOperationRefusedException( ErrorText.OpenARevisionFirst );
        var anchors = updated.ChangedAnchors( expected ).ToArray();
        if ( anchors.Any( anchor => FindBuffer( BookSide.Revision, anchor.Path )?.Modified == true ) )
        {
            throw new BookOperationRefusedException( ErrorText.ReferenceAnchorDraftPending );
        }
        if ( !anchors.All( anchor => CitationAnchors.ResolvesAsSaved( revision, anchor ) ) )
        {
            throw new BookOperationRefusedException( ErrorText.ReferenceAnchorChanged );
        }

        _history.Push( Capture( revision, CancellationToken.None ) with
        {
            References = Project.References,
            ReferencesOnly = true
        } );
        Project.ReplaceReferences( updated );
        Touch();
    }
}
