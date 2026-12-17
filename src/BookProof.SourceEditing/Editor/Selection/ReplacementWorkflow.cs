using Vipl.BookProof.DocumentNavigation;

namespace Vipl.BookProof.SourceEditing;

/// <summary>Coordinates Find edits and refreshes only the view that accepted the batch.</summary>
public sealed class ReplacementWorkflow(
    Func<ReplacementSession?> current,
    Func<Task<ReplacementQuery?>> query,
    Func<string> replacement,
    Func<DraftReplacementPlan, Task<bool>> confirm,
    Func<Task> refresh,
    Action<string> report )
{
    public bool CanUndo => current()?.CanUndo == true;

    public async Task PreviewAsync( bool all )
    {
        if ( current() is not { } owner || await query() is not { } result || !ReferenceEquals( current(), owner ) )
        {
            throw new BookOperationRefusedException( SourceEditingText.RunFindInTheCurrentSessionBeforeReplacing );
        }

        var message = await owner.PreviewAsync( result, replacement(), all,
            async plan => await confirm( plan ) && ReferenceEquals( owner, current() ) );
        if ( message is not null )
        {
            await RefreshAsync( owner, message );
        }
    }

    public Task UndoAsync() => current() is { } owner && owner.UndoReplacement()
        ? RefreshAsync( owner, SourceEditingText.ReplacementBatchUndoneOtherDraftsRetained )
        : Task.CompletedTask;

    private async Task RefreshAsync( ReplacementSession owner, string message )
    {
        if ( !ReferenceEquals( current(), owner ) )
            return;
        await refresh();
        if ( ReferenceEquals( current(), owner ) )
        {
            report( message );
        }
    }
}
