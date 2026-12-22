using Vipl.BookProof.Projects.Localization;

namespace Vipl.BookProof.References;

/// <summary>A dismissed or superseded preview has no status to publish to the active workspace.</summary>
internal readonly record struct CitationRefreshResult( string? Message, bool Applied = false );

/// <summary>Prepares an offline refresh and keeps the preview and its transaction in the invoking session.</summary>
internal sealed class CitationRefreshWorkflow( Func<EditingSession> currentSession, Func<string?> unavailable, Func<CitationRefreshPlan, Task<bool?>> preview )
{
    public async Task<CitationRefreshResult> RunAsync( CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        var session = currentSession();
        if ( unavailable() is { } blocked )
            return new( blocked );
        if ( session.Project.After is not { } revision )
            return new( ProjectsErrors.OpenARevisionFirst );

        var library = session.Project.Citations;
        var plan = await Task.Run( () => CitationRefresh.Prepare( library, revision, ct ), ct );
        if ( Refusal() is { } refusal )
            return refusal;
        if ( await preview( plan ) != true )
            return default;
        if ( Refusal() is { } stale )
            return stale;
        if ( plan.Changes.IsEmpty )
            return new( ReferenceUiText.RefreshCitationsUpToDate );

        await session.RefreshCitationsAsync( plan, ct );
        if ( !ReferenceEquals( currentSession(), session ) || ct.IsCancellationRequested )
            return default;
        return new( ReferenceUiText.Format( ReferenceUiText.RefreshCitationsApplied, plan.Changes.Length, plan.Paths.Count() ), Applied: true );

        CitationRefreshResult? Refusal()
        {
            ct.ThrowIfCancellationRequested();
            if ( !ReferenceEquals( currentSession(), session ) )
                return new CitationRefreshResult();
            return ( unavailable() ?? session.CitationRefreshRefusal( plan ) ) is { } reason ? new( reason ) : null;
        }
    }
}
