using Vipl.BookProof.Projects.Localization;
using Vipl.BookProof.References.Localization;

namespace Vipl.BookProof.References;

public static class ReferenceProject
{
    extension( ReviewProject project )
    {
        public ReferenceSystemLibrary References => project.Section<ReferenceSystemLibrary>();
    }

    public static async Task<ReviewProject> LoadAsync( string path, CancellationToken cancellationToken = default )
    {
        var project = await ReviewProject.LoadAsync( path, cancellationToken ).ConfigureAwait( false );
        _ = project.References;
        _ = project.Citations;
        return project;
    }

    /// <summary>
    /// Commits a reference system edit (#606) against the snapshot from which the caller prepared it, as one Undo step that keeps
    /// pending drafts. A stale snapshot is refused; a new or moved anchor must match the committed XHTML of its side exactly (#609: the
    /// revision, or the read-only original) and a revision anchor cannot target a document with a pending draft. An identical replacement
    /// records nothing.
    /// </summary>
    public static void ChangeReferences( this EditingSession session, ReferenceSystemLibrary expected, ReferenceSystemLibrary updated )
    {
        ArgumentNullException.ThrowIfNull( updated );
        if ( !ReferenceEquals( expected, session.Project.References ) )
        {
            throw new BookOperationRefusedException( ReferencesErrors.ReferenceSystemsChanged );
        }

        updated.Validate();
        if ( expected.Equals( updated ) )
            return;

        if ( session.Project.After is null )
        {
            throw new BookOperationRefusedException( ProjectsErrors.OpenARevisionFirst );
        }
        var anchors = updated.ChangedAnchors( expected ).ToArray();
        if ( anchors.Any( entry => session.FindBuffer( entry.Side, entry.Anchor.Path )?.Modified == true ) )
        {
            throw new BookOperationRefusedException( ReferencesErrors.ReferenceAnchorDraftPending );
        }
        if ( !anchors.All( entry => session.BookFor( entry.Side ) is { } text && CitationAnchors.ResolvesAsSaved( text, entry.Anchor ) ) )
        {
            throw new BookOperationRefusedException( ReferencesErrors.ReferenceAnchorChanged );
        }

        session.ChangeSection( expected, updated, ReferencesErrors.ReferenceSystemsChanged );
    }
}
