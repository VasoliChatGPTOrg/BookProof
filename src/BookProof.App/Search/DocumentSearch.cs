namespace Vipl.BookProof.App.Search;

internal sealed record SearchRequest( BookSide Side, string? Path, bool Pdf, FindScope Scope, bool Rendered, SourceSearchOptions Settings, string Query );

internal sealed record SearchSnapshot( EditingSession Session, IReadOnlyDictionary<BookSide, Book> Books,
    SourceSearchResult Result, string Target, IReadOnlyList<string> Skipped )
{
    internal bool Complete => Result is { Truncated: false, Unmapped: 0 } && Skipped.Count == 0;
}

internal sealed class DocumentSearch : IDisposable
{
    /// <summary>Rendered searches lay out whole books, so one runs at a time.</summary>
    private readonly WorkerSlots _rendered = new( 1 );

    internal SearchSnapshot? Current { get; set; }

    internal async Task<SearchSnapshot> FindAsync( EditingSession session, SearchRequest request, CancellationToken ct )
    {
        var captured = new SearchInputCapture( session, request ).Capture();
        var result = await MatchAsync( captured, request, ct ).ConfigureAwait(false);
        return new( session, captured.Books, result, captured.Target, captured.Skipped.AddRange( result.SkippedResources ) );
    }

    private async Task<SourceSearchResult> MatchAsync( CapturedSearch captured, SearchRequest request, CancellationToken ct )
    {
        var inputs = captured.Inputs;
        var resources = captured.Resources;
        if ( !request.Rendered )
            return await Task.Run( () => SourceSearch.Find( inputs, request.Query, ct: ct, options: request.Settings ), ct ).ConfigureAwait(false);
        using var slot = await _rendered.EnterAsync( ct ).ConfigureAwait(false);
        return await Task.Run( () => SourceSearch.FindRendered( inputs, request.Query, resources, ct: ct, options: request.Settings ), ct ).ConfigureAwait(false);
    }

    public void Dispose() => _rendered.Dispose();
}
