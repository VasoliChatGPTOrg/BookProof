using Vipl.BookProof.Projects.Localization;

namespace Vipl.BookProof.Projects;

/// <summary>Identifies the exact revision and set of open drafts used to prepare a proposed edit.</summary>
public sealed class RevisionDraftStamp
{
    private readonly Guid _session;
    private readonly long _version;
    private readonly BookRevision _revision;
    private readonly ImmutableArray<( SourceBuffer Buffer, int Revision )> _buffers;

    public RevisionDraftStamp( EditingSession session )
    {
        _session = session.Id;
        _version = session.ChangeVersion;
        _revision = BookRevision.Capture( session.Project.After ?? throw new BookOperationRefusedException( ProjectsErrors.OpenARevisionEPUBFirst ) );
        _buffers = [ .. session.Buffers.Select( entry => ( entry, entry.Revision ) ) ];
    }

    public bool IsCurrent( EditingSession session ) =>
        _session == session.Id && _version == session.ChangeVersion && _revision.MatchesCurrent( session.Project.After )
        && session.Buffers.Count == _buffers.Length && _buffers.All( entry => entry.Buffer.Revision == entry.Revision && session.Buffers.Contains( entry.Buffer ) );

    /// <summary>Folds a current transformation into the last draft edit and maps its viewport in the same step.</summary>
    public bool TryNormalizeDraft( EditingSession session, SourceBuffer buffer, SourceFileTransformation file )
    {
        if ( !IsCurrent( session ) || buffer.Side != BookSide.Revision || !session.Buffers.Contains( buffer )
            || buffer.Path != file.Path || buffer.Draft != file.Before || buffer.LatestDraftChange is null )
            return false;
        buffer.NormalizeLatestDraft( file );
        file.MapView( session.Workspace.ViewFor( BookSide.Revision, file.Path ) );
        return true;
    }
}
