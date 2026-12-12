using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Vipl.BookProof.Core;

namespace Vipl.BookProof.Ribbon;

/// <summary>The result groups of Search Everywhere, in the order All lists them.</summary>
public enum SearchCategory
{
    All, Actions, Text, Structure, Files, Changes
}

/// <summary>
/// A Search Everywhere result that leads to a place rather than a command: a text match, a heading, ID or printed page, a
/// resource, or a comparison change. Text matches keep the books they were found in so navigation can detect later edits.
/// </summary>
public sealed record PlaceMatch( SearchCategory Category, string Title, string Detail, object Target )
{
    public IReadOnlyDictionary<BookSide, Book>? SearchedBooks { get; init; }
}

public enum FindScope
{
    CurrentDocument, Revision, Changes,

    /// <summary>Every loaded book, the revision first; Search Everywhere uses it and the Find panel does not offer it.</summary>
    LoadedBooks
}

public sealed record SearchRequest( BookSide Side, string? Path, bool Pdf, FindScope Scope, bool Rendered, SourceSearchOptions Settings, string Query );

/// <summary>One search category. A provider only receives the current search, never the palette or the window.</summary>
public delegate Task<IReadOnlyList<PlaceMatch>> FindPlaces( EditingSession session, SearchRequest request, int limit, CancellationToken ct );

public sealed record PlaceSearchProvider( SearchCategory Category, FindPlaces FindAsync );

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
