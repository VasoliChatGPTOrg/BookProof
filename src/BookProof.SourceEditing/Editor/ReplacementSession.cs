namespace Vipl.BookProof.SourceEditing;

/// <summary>Owns the inverse replacement batch for one editable view. A new revision invalidates it permanently.</summary>
public sealed class ReplacementSession : ISessionParticipant<EditingSession>
{
    private EditingSession? _session;
    private Book? _revision;
    private DraftReplacementPlan? _undo;

    public bool CanUndo => _undo is not null && ReferenceEquals( _revision, _session?.Project.After );

    public event Action? UndoChanged;

    void ISessionParticipant<EditingSession>.Activate( EditingSession session )
    {
        _session = session;
        _revision = session.Project.After;
    }

    void ISessionParticipant<EditingSession>.OnChanged()
    {
        if ( _session is not { } session || ReferenceEquals( _revision, session.Project.After ) )
            return;
        _revision = session.Project.After;
        if ( _undo is null )
            return;
        _undo = null;
        UndoChanged?.Invoke();
    }

    public bool ApplyReplacement( DraftReplacementPlan plan )
    {
        if ( _session is not { } session || _revision is not { } book || !ReferenceEquals( book, session.Project.After ) )
            return false;
        var inverse = session.ApplyReplacement( plan );
        if ( _session is null || !ReferenceEquals( book, session.Project.After ) )
            return false;

        _undo = inverse;
        UndoChanged?.Invoke();
        return true;
    }

    public bool UndoReplacement()
    {
        if ( !CanUndo || _session is not { } session || _undo is not { } plan )
            return false;
        session.ApplyReplacement( plan );
        _undo = null;
        UndoChanged?.Invoke();
        return true;
    }

    public void Dispose()
    {
        UndoChanged = null;
        _session = null;
        _revision = null;
        _undo = null;
    }
}
