using Vipl.BookProof.DocumentNavigation;
using Vipl.BookProof.Modules;
using Vipl.BookProof.ReviewEngine;

namespace Vipl.BookProof.Navigation;

/// <summary>Find and the palette both require the committed comparison that supplied the row.</summary>
internal sealed record ComparisonSearch( EditingSession Session, ReviewAnalysis Review, Comparison Comparison )
{
    internal static ComparisonSearch? Capture( EditingSession session, ReviewAnalysis review ) =>
        review.Comparison is { } comparison && review.IsComparisonCurrent( session.Project ) ? new( session, review, comparison ) : null;

    internal bool IsCurrent( EditingSession session ) => ReferenceEquals( Session, session ) &&
        ReferenceEquals( Review.Comparison, Comparison ) && Review.IsComparisonCurrent( session.Project );
}

public sealed record SearchSnapshot( EditingSession Session, IReadOnlyDictionary<BookSide, Book> Books,
    SourceSearchResult Result, string Target, IReadOnlyList<string> Skipped )
{
    private ComparisonSearch? Changes { get; init; }

    public static SearchSnapshot? ForChanges( EditingSession session, ReviewAnalysis review, string target )
    {
        if ( ComparisonSearch.Capture( session, review ) is not { } search )
            return null;
        return new( session, ImmutableDictionary<BookSide, Book>.Empty, new( [], false ), target, [] )
        {
            Changes = search
        };
    }

    public bool Complete => Result is { Truncated: false, Unmapped: 0 } && Skipped.Count == 0;

    internal bool BelongsTo( EditingSession session ) => ReferenceEquals( Session, session ) &&
        Books.All( pair => ReferenceEquals( pair.Value, session.BookFor( pair.Key ) ) ) && Changes?.IsCurrent( session ) != false;
}

/// <summary>Owns read-only Find results for one view of the document.</summary>
public sealed class FindSession : ISessionParticipant<EditingSession>
{
    private readonly LatestOperation _work = new();
    private EditingSession? _session;
    private Book? _original, _revision;

    public Task Pending { get; private set; } = Task.CompletedTask;

    public SearchSnapshot? Current
    {
        get => _session is { } session && SameBooks( session ) && field?.BelongsTo( session ) == true ? field : null;
        private set;
    }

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
        _original = session.Project.Before;
        _revision = session.Project.After;
        Current = null;
        _work.Cancel();
    }

    private bool SameBooks( EditingSession session ) =>
        ReferenceEquals( _original, session.Project.Before ) && ReferenceEquals( _revision, session.Project.After );

    /// <summary>A queued command belongs to the query it started with, even when another query finishes first.</summary>
    public async Task<SearchSnapshot?> ResultAsync()
    {
        var pending = Pending;
        await pending;
        return ReferenceEquals( pending, Pending ) ? Current : null;
    }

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

    public void Dispose()
    {
        _session = null;
        _original = _revision = null;
        Current = null;
        _work.Dispose();
    }
}
