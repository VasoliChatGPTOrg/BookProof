namespace Vipl.BookProof.SourceEditing;

/// <summary>The results of one search and the row selected from that same search.</summary>
public sealed record ReplacementQuery( IReadOnlyList<SourceSearchMatch> Matches, bool Complete, SourceSearchMatch? Selected )
{
    internal IReadOnlyList<SourceSearchMatch> Targets( bool all )
    {
        if ( all )
        {
            if ( !Complete )
            {
                throw new BookOperationRefusedException( SourceEditingText.ReplaceAllRequiresCompleteResultsWithoutTruncationSkippedResources );
            }

            return Matches;
        }

        if ( Selected is not { } hit )
            return [];
        if ( !Matches.Any( match => ReferenceEquals( match, hit ) ) )
        {
            throw new BookOperationRefusedException( SourceEditingText.RunFindInTheCurrentSessionBeforeReplacing );
        }

        return [ hit ];
    }
}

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

    /// <summary>Preview a literal replacement and apply it only to the original view and revision.</summary>
    public async Task<string?> PreviewAsync( ReplacementQuery query, string replacement, bool all,
        Func<DraftReplacementPlan, Task<bool>> confirm )
    {
        if ( _session is not { } session )
        {
            throw new BookOperationRefusedException( SourceEditingText.RunFindInTheCurrentSessionBeforeReplacing );
        }

        var revision = session.Project.After;
        var plan = session.PreviewReplacement( query.Targets( all ), replacement );
        if ( !await confirm( plan ) || !ReferenceEquals( revision, session.Project.After ) || !ApplyReplacement( plan ) )
            return null;
        return ControlsText.Format( SourceEditingText.ReplacedMatchesInRevisionDraftFilesUndoReplacementRestores, plan.Matches, plan.Edits.Count );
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
