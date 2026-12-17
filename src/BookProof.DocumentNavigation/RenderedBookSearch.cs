namespace Vipl.BookProof.DocumentNavigation;

/// <summary>A read-only search of one loaded book. Matching uses captured text without opening chapter buffers.</summary>
public sealed class RenderedBookSearch
{
    private readonly Guid _session;
    private readonly BookRevision _revision;

    private RenderedBookSearch( Guid session, BookRevision revision, SourceSearchResult result )
    {
        _session = session;
        _revision = revision;
        Result = result;
    }

    public SourceSearchResult Result { get; }

    /// <summary>Capture on the session thread, then render and match off that thread. An absent book has no search.</summary>
    public static async Task<RenderedBookSearch?> FindAsync( EditingSession session, BookSide side, string query,
        SourceSearchOptions? options = null, CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        if ( session.BookFor( side ) is not { } book )
            return null;
        var revision = BookRevision.Capture( book );
        var documents = ImmutableArray.CreateBuilder<SourceSearchInput>();
        foreach ( var document in book.AllDocuments )
        {
            ct.ThrowIfCancellationRequested();
            documents.Add( SourceSearch.CaptureInput( session, side, document.Path, readOnly: true ) );
        }
        var resources = new Dictionary<BookSide, IReadOnlyDictionary<string, ImmutableArray<byte>>>
        {
            [ side ] = book.Resources.Snapshot()
        };
        var inputs = documents.ToImmutable();
        var id = session.Id;
        var result = await Task.Run( () => SourceSearch.FindRendered( inputs, query, resources, options: options, ct: ct ), ct ).ConfigureAwait( false );
        return new( id, revision, result );
    }

    /// <summary>Never send stale offsets or a match from another search to a reading viewport.</summary>
    public DocumentSelection? SelectionFor( EditingSession session, SourceSearchMatch match )
    {
        var input = match.Document;
        if ( session.Id != _session || !_revision.MatchesCurrent( session.BookFor( input.Side ) )
            || !Result.Matches.Any( candidate => ReferenceEquals( candidate, match ) ) )
            return null;
        var buffer = session.FindBuffer( input.Side, input.Path );
        return buffer?.Error is null && ( buffer?.Draft ?? _revision.Book!.GetDocumentSource( input.Path ) ) == input.Source
            ? match.Selection : null;
    }
}
