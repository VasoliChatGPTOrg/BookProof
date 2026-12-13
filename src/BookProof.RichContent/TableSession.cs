using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.RichContent;

/// <summary>Run the Core operation on a private source snapshot. Only the owning view may adopt its result.</summary>
public sealed record TableTransform( TableCommand Command, ValidationProfile Profile, Func<bool> IsCurrent )
{
    public SourceStructureResult Apply( string source, int anchor, int active, CancellationToken cancellation ) =>
        SourceTables.Apply( source, anchor, active, new( Command.Operation ), Profile, cancellation );
}

public sealed class TableSession : ISessionParticipant<EditingSession>
{
    private EditingSession? _session;

    void ISessionParticipant<EditingSession>.Activate( EditingSession session ) => _session = session;

    void ISessionParticipant<EditingSession>.OnChanged()
    {
        // A worker compares the captured version at adoption, including edits before the change notification.
    }

    public void Dispose() => _session = null;

    internal TableTransform? Prepare( TableCommand command )
    {
        if ( _session is not { } session )
            return null;
        var version = session.ChangeVersion;
        return new( command, session.Project.Profile, () => ReferenceEquals( session, _session ) && session.ChangeVersion == version );
    }
}
