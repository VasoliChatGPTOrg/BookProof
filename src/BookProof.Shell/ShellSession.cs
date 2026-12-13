using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Shell;

/// <summary>One document view owns the pending switch even if two windows share a project.</summary>
public sealed class ShellSession : ISessionParticipant<EditingSession>
{
    private EditingSession? _session;
    private WorkspaceSwitch? _pending;

    void ISessionParticipant<EditingSession>.Activate( EditingSession session ) => _session = session;

    void ISessionParticipant<EditingSession>.OnChanged()
    {
        // Returning to the same layout later must not revive a superseded picker.
        if ( _pending is { IsCurrent: false } )
        {
            _pending = null;
        }
    }

    public void Dispose()
    {
        _pending = null;
        _session = null;
    }

    public string? Unavailable( WorkspaceKind kind, Func<string, string> text )
    {
        if ( _session is not { } session )
            return text( "WorkspaceNotIncluded" );
        if ( session.Project.After is not null )
            return null;
        if ( WorkspaceCatalog.ModeFor( kind ) != WorkMode.Compare )
            return text( "OpenARevisionEPUBFirst" );
        return session.Project.Before is null ? text( "OpenABookSourceBeforeUsingOrSavingA" ) : null;
    }

    public WorkspaceSwitch? Prepare( WorkspaceDescriptor target )
    {
        if ( _session is not { } session )
            return null;
        var state = session.Workspace;
        var revision = session.Project.After;
        _pending = new( state, target, request => ReferenceEquals( request, _pending ) && ReferenceEquals( state, session.Workspace ) &&
            ReferenceEquals( revision, session.Project.After ) );
        return _pending;
    }
}

public sealed class WorkspaceSwitch
{
    private readonly WorkspaceState _state;
    private readonly WorkspaceDescriptor _target;
    private readonly Func<WorkspaceSwitch, bool> _current;
    private readonly WorkspaceKind? _from;
    private bool _entered;

    internal WorkspaceSwitch( WorkspaceState state, WorkspaceDescriptor target, Func<WorkspaceSwitch, bool> current )
    {
        _state = state;
        // Loading the missing Original changes Mode and therefore ActiveWorkspace before the picker returns.
        _from = state.Workspace;
        _target = target;
        _current = current;
    }

    public bool IsCurrent => _current( this ) && ( _entered ? _state.ActiveWorkspace == _target.Kind : _state.Workspace == _from );

    public bool TryEnter( WorkspaceKind previous, WorkspaceSurfaceState outgoing, out WorkspaceSurfaceState? saved )
    {
        saved = null;
        if ( _entered || !IsCurrent )
            return false;
        _entered = true;
        _state.Surfaces[ previous ] = outgoing;
        _state.Workspace = _target.Kind;
        _state.Mode = _target.Mode;
        saved = _state.Surfaces.GetValueOrDefault( _target.Kind );
        return true;
    }
}
