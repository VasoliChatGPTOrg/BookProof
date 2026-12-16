using Vipl.BookProof.DocumentNavigation;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Navigation;

public sealed class DocumentSearch( SearchText text ) : IDisposable
{
    /// <summary>Rendered searches lay out whole books, so one runs at a time.</summary>
    private readonly WorkerSlots _rendered = new( 1 );

    public async Task<SearchSnapshot> FindAsync( EditingSession session, SearchRequest request, CancellationToken ct )
    {
        var captured = CapturedSearch.Capture( session, request, text, ct );
        var result = await MatchAsync( captured, request, ct );
        return new( session, captured.Books, result, captured.Target, captured.Skipped.AddRange( result.SkippedResources ) );
    }

    private async Task<SourceSearchResult> MatchAsync( CapturedSearch captured, SearchRequest request, CancellationToken ct )
    {
        var inputs = captured.Inputs;
        var resources = captured.Resources;
        if ( !request.Rendered )
            return await Task.Run( () => SourceSearch.Find( inputs, request.Query, ct: ct, options: request.Settings ), ct );
        using var slot = await _rendered.EnterAsync( ct );
        return await Task.Run( () => SourceSearch.FindRendered( inputs, request.Query, resources, ct: ct, options: request.Settings ), ct );
    }

    public void Dispose() => _rendered.Dispose();
}
