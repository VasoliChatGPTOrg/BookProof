using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Shell;

/// <summary>One document view owns the pending switch even if two windows share a project.</summary>
public sealed class ShellSession : ISessionParticipant<EditingSession>
{
    private WorkspaceSwitch? _pending;

    public AssistantAccess Assistant => field ??= new( this );

    void ISessionParticipant<EditingSession>.Activate( EditingSession session ) => Editing = session;

    void ISessionParticipant<EditingSession>.OnChanged()
    {
        Assistant.InvalidateConsent();
        // Returning to the same layout later must not revive a superseded picker.
        if ( _pending is { IsCurrent: false } )
        {
            _pending = null;
        }
    }

    public void Dispose()
    {
        _pending = null;
        Assistant.Disconnect();
        Editing = null;
    }

    internal EditingSession? Editing { get; private set; }

    /// <summary>The Original may arrive through the picker. A project or revision change retires that request.</summary>
    public async Task<bool> ComparisonReadyAsync( Func<Task> chooseOriginal, Action missing )
    {
        if ( Editing is not { } session )
            return false;
        var project = session.Project;
        var revision = project.After;
        if ( revision is null || project.Before is not null || !project.PdfContent.IsDefault )
            return true;
        await chooseOriginal();
        if ( !ReferenceEquals( Editing, session ) || !ReferenceEquals( revision, project.After ) )
            return false;
        if ( project.Before is not null )
            return true;
        missing();
        return false;
    }

    public string? Unavailable( WorkspaceKind kind, Func<string, string> text )
    {
        if ( Editing is not { } session )
            return text( "WorkspaceNotIncluded" );
        if ( session.Project.After is not null )
            return null;
        if ( WorkspaceCatalog.ModeFor( kind ) != WorkMode.Compare )
            return text( "OpenARevisionEPUBFirst" );
        return session.Project.Before is null ? text( "OpenABookSourceBeforeUsingOrSavingA" ) : null;
    }

    public WorkspaceSwitch? Prepare( WorkspaceDescriptor target )
    {
        if ( Editing is not { } session )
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
