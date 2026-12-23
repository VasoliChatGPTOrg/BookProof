namespace Vipl.BookProof.PrintModel;

/// <summary>One undoable change of a print profile: the whole profile before and after it, and what a person calls it.</summary>
public sealed record PrintProfileChange( PrintProfile Before, PrintProfile After, string Description, string? MergeKey );

/// <summary>
/// The undo and redo steps of the profile a settings inspector edits. Each step is one whole profile change, such as a
/// field edit, a field, category or group reset, a ribbon command or another profile taken into the project, so undoing
/// it returns exactly the profile before it. Successive edits that share a merge key, such as the values a number field
/// reports while a person types, form one step. Only the most recent steps are kept; the history belongs to one project.
/// </summary>
public sealed class PrintProfileHistory
{
    /// <summary>How many steps undo can go back; older steps are forgotten first.</summary>
    public const int MaximumSteps = 100;

    private readonly LinkedList<PrintProfileChange> _undo = new();
    private readonly Stack<PrintProfileChange> _redo = new();

    public PrintProfileChange? NextUndo => _undo.Last?.Value;

    public PrintProfileChange? NextRedo => _redo.TryPeek( out var next ) ? next : null;

    public int UndoCount => _undo.Count;

    /// <summary>The last step undo can go back over that changed what a print is laid out from, and not only which of its pages an output writes (#418); null where none did.</summary>
    public PrintProfileChange? LastLayoutChange => _undo.Reverse().FirstOrDefault( change => PrintOutputRange.Without( change.Before ) != PrintOutputRange.Without( change.After ) );

    /// <summary>
    /// Records a change; a change that changes nothing is not a step. A new change clears the redo steps. A change with
    /// the merge key of the last step that continues from it extends that step instead of adding one, and removes it when
    /// the step then changes nothing.
    /// </summary>
    public void Record( PrintProfile before, PrintProfile after, string description, string? mergeKey = null )
    {
        if ( before == after )
            return;
        _redo.Clear();
        if ( mergeKey is not null && _undo.Last is { } last && last.Value.MergeKey == mergeKey && last.Value.After == before )
        {
            // Edits that end where the step began, such as a choice made and taken back, leave nothing to undo.
            if ( last.Value.Before == after )
            {
                _undo.RemoveLast();
                return;
            }

            last.Value = last.Value with
            {
                After = after
            };
            return;
        }

        _undo.AddLast( new PrintProfileChange( before, after, description, mergeKey ) );
        if ( _undo.Count > MaximumSteps )
        {
            _undo.RemoveFirst();
        }
    }

    /// <summary>Steps back over the last change and returns the profile before it, or null when there is nothing to undo.</summary>
    public PrintProfile? Undo()
    {
        if ( _undo.Last is not { } last )
            return null;
        _undo.RemoveLast();
        _redo.Push( last.Value );
        return last.Value.Before;
    }

    /// <summary>Repeats the last undone change and returns the profile after it, or null when there is nothing to redo.</summary>
    public PrintProfile? Redo()
    {
        if ( !_redo.TryPop( out var next ) )
            return null;
        _undo.AddLast( next );
        return next.After;
    }

    /// <summary>Forgets every step, for example when another project's profile is shown.</summary>
    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
    }
}
