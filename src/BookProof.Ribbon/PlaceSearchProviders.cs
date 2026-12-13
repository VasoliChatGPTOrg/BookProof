using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Vipl.BookProof.Core;

namespace Vipl.BookProof.Ribbon;

/// <summary>Search Everywhere offers only installed categories in the original All order.</summary>
public sealed class PlaceSearchProviders
{
    private readonly ImmutableArray<PlaceSearchProvider> _providers;

    public ImmutableArray<SearchCategory> Categories { get; }

    public bool HasPlaces => !_providers.IsEmpty;

    public PlaceSearchProviders( IEnumerable<PlaceSearchProvider> providers, Func<SearchCategory, string> invalid )
    {
        _providers = [ .. providers.OrderBy( provider => provider.Category ) ];
        var seen = new HashSet<SearchCategory> { SearchCategory.All, SearchCategory.Actions };
        if ( _providers.FirstOrDefault( provider => !Enum.IsDefined( provider.Category ) || !seen.Add( provider.Category ) ) is { } conflict )
        {
            throw new InvalidOperationException( invalid( conflict.Category ) );
        }
        Categories = [ SearchCategory.All, SearchCategory.Actions, .. _providers.Select( provider => provider.Category ) ];
    }

    /// <summary>Keep completed groups available to the host if a later provider fails.</summary>
    public async IAsyncEnumerable<PlaceMatch> FindAsync( EditingSession session, SearchRequest request, SearchCategory category, int limit,
        [ EnumeratorCancellation ] CancellationToken ct )
    {
        foreach ( var provider in _providers.Where( provider => category == SearchCategory.All || provider.Category == category ) )
        {
            ct.ThrowIfCancellationRequested();
            var matches = await provider.FindAsync( session, request, limit, ct );
            ct.ThrowIfCancellationRequested();
            foreach ( var match in matches.Take( limit ) )
            {
                ct.ThrowIfCancellationRequested();
                yield return match;
            }
        }
    }
}
