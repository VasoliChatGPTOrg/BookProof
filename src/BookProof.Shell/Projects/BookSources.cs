using Vipl.BookProof.Core;

namespace Vipl.BookProof.Shell;

/// <summary>Attach or detach a book in the active project. A removal confirms the exact drafts the user saw.</summary>
public sealed class BookSources( Func<EditingSession?> current, FileWriteState writes, Action capture,
    Func<IDisposable> lockInputs, Func<BookSide, Task> present )
{
    public async Task LoadAsync( BookSide side, Book book )
    {
        if ( current() is not { } session )
            return;
        RequireIdle();
        capture();
        using var input = lockInputs();
        session.SetBook( side, book );
        writes.ClearFailure( FileWrite.Project );
        writes.ClearFailure( FileWrite.Revision );
        await present( side );
    }

    public async Task<string?> RemoveAsync( BookSide side, Func<string, string, Task<ConfirmationChoice>> confirm )
    {
        if ( current() is not { } session || session.BookFor( side ) is not { } book )
            return null;
        var version = session.ChangeVersion;
        var drafts = side == BookSide.Revision ? session.Buffers.Where( buffer => buffer.Side == side && buffer.Modified ).ToArray() : [];
        var choice = await confirm( book.Title, Consequence( side, drafts.Length ) );
        if ( choice != ConfirmationChoice.Discard || !ReferenceEquals( session, current() ) || !ReferenceEquals( session.BookFor( side ), book )
            || version != session.ChangeVersion )
            return null;

        RequireIdle();
        capture();
        foreach ( var draft in drafts )
        {
            draft.Discard();
        }
        session.RemoveBook( side );
        session.Workspace.ThreeWay = false;
        await present( side );
        if ( !ReferenceEquals( session, current() ) || session.BookFor( side ) is not null )
            return null;
        var caption = side == BookSide.Original ? ControlsText.Original : ControlsText.Revision;
        return ControlsText.Format( ShellText.BookSourceRemoved, caption );
    }

    private void RequireIdle()
    {
        if ( writes.InProgress )
        {
            throw new BookOperationRefusedException( ShellText.WaitForTheFileWriteBeforeReplacingABook );
        }
    }

    private static string Consequence( BookSide side, int count ) => side == BookSide.Original ? ShellText.RemoveOriginalConsequence
        : count == 0 ? ShellText.RemoveRevisionConsequence
        : ShellText.RemoveRevisionConsequence + " " + ControlsText.Format( ShellText.RemoveRevisionDiscardsDrafts, count );
}
