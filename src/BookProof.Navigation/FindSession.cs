using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Navigation;

public sealed record SearchSnapshot( EditingSession Session, IReadOnlyDictionary<BookSide, Book> Books,
    SourceSearchResult Result, string Target, IReadOnlyList<string> Skipped )
{
    public bool Complete => Result is { Truncated: false, Unmapped: 0 } && Skipped.Count == 0;

    internal bool BelongsTo( EditingSession session ) => ReferenceEquals( Session, session ) &&
        Books.All( pair => ReferenceEquals( pair.Value, session.BookFor( pair.Key ) ) );
}

/// <summary>Owns Find results and the inverse replacement for one view of the document.</summary>
public sealed class FindSession : ISessionParticipant<EditingSession>
{
    private readonly LatestOperation _work = new();
    private EditingSession? _session;
    private Book? _original, _revision;
    private DraftReplacementPlan? _undo;

    public Task Pending { get; private set; } = Task.CompletedTask;

    public SearchSnapshot? Current
    {
        get => _session is { } session && SameBooks( session ) ? field : null;
        private set;
    }

    public bool CanUndo => _undo is not null && ReferenceEquals( _revision, _session?.Project.After );

    public event Action? UndoChanged;

    void ISessionParticipant<EditingSession>.Activate( EditingSession session )
    {
        _session = session;
        _original = session.Project.Before;
        _revision = session.Project.After;
    }

    void ISessionParticipant<EditingSession>.OnChanged()
    {
        if ( _session is not { } session || SameBooks( session ) )
            return;
        var replaced = !ReferenceEquals( _revision, session.Project.After );
        _original = session.Project.Before;
        _revision = session.Project.After;
        Current = null;
        _work.Cancel();
        if ( !replaced || _undo is null )
            return;
        _undo = null;
        UndoChanged?.Invoke();
    }

    private bool SameBooks( EditingSession session ) =>
        ReferenceEquals( _original, session.Project.Before ) && ReferenceEquals( _revision, session.Project.After );

    public void Cancel() => _work.Cancel();

    public void Queue( Func<CancellationToken, Task<SearchSnapshot?>> search, Action<SearchSnapshot> display )
    {
        if ( _session is not { } session )
            return;

        Current = null;
        var previous = Pending;
        var pending = _work.RunAsync( async operation =>
        {
            var result = await search( operation.Token );
            if ( !operation.IsCurrent || result is null || !SameBooks( session ) || !result.BelongsTo( session ) )
                return;

            Current = result;
            display( result );
        } );
        // Cancelling the previous query can synchronously start another search.
        if ( ReferenceEquals( Pending, previous ) )
        {
            Pending = pending;
        }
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
        _original = _revision = null;
        Current = null;
        _undo = null;
        _work.Dispose();
    }
}
