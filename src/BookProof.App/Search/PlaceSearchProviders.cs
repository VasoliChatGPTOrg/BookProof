using Microsoft.Extensions.DependencyInjection;

namespace Vipl.BookProof.App.Search;

/// <summary>One search category. A provider only receives the current search, never the palette or the window.</summary>
internal delegate Task<IReadOnlyList<PlaceMatch>> FindPlaces( EditingSession session, SearchRequest request, int limit, CancellationToken ct );

internal sealed record PlaceSearchProvider( SearchCategory Category, FindPlaces FindAsync );

/// <summary>Search Everywhere offers only installed categories in the original All order.</summary>
internal sealed class PlaceSearchProviders
{
    private readonly ImmutableArray<PlaceSearchProvider> _providers;

    internal ImmutableArray<SearchCategory> Categories { get; }

    internal bool HasPlaces => !_providers.IsEmpty;

    public PlaceSearchProviders( IEnumerable<PlaceSearchProvider> providers )
    {
        _providers = [ .. providers.OrderBy( provider => provider.Category ) ];
        var seen = new HashSet<SearchCategory> { SearchCategory.All, SearchCategory.Actions };
        foreach ( var provider in _providers )
        {
            if ( !Enum.IsDefined( provider.Category ) || !seen.Add( provider.Category ) )
            {
                throw new InvalidOperationException( UiText.Format( UiText.InvalidSearchRegistration, provider.Category ) );
            }
        }
        Categories = [ SearchCategory.All, SearchCategory.Actions, .. _providers.Select( provider => provider.Category ) ];
    }

    internal IEnumerable<PlaceSearchProvider> For( SearchCategory category ) =>
        _providers.Where( provider => category == SearchCategory.All || provider.Category == category );

    internal static void Register( IServiceCollection services )
    {
        services.AddSingleton<PlaceSearchProviders>();
        services.AddSingleton( provider => Text( provider.GetRequiredService<DocumentSearch>() ) );
        services.AddSingleton( new PlaceSearchProvider( SearchCategory.Structure, StructureAsync ) );
        services.AddSingleton( new PlaceSearchProvider( SearchCategory.Files, FilesAsync ) );
        services.AddSingleton( provider => Changes( provider.GetRequiredService<ReviewAnalysis>() ) );
    }

    private static PlaceSearchProvider Text( DocumentSearch search ) =>
        new( SearchCategory.Text,
            async ( session, request, limit, ct ) =>
        {
            var snapshot = await search.FindAsync( session, request, ct );
            return [ .. snapshot.Result.Matches
                .Take( limit )
                .Select( match => new PlaceMatch( SearchCategory.Text, match.Excerpt, FindResults.Location( match ), match )
                {
                    SearchedBooks = snapshot.Books
                } ) ];
        } );

    private static Task<IReadOnlyList<PlaceMatch>> StructureAsync( EditingSession session, SearchRequest request, int limit, CancellationToken ct )
    {
        var documents = new SearchInputCapture( session, request ).Capture().Inputs;
        return Task.Run( () => SearchEverywhere.Structure( documents, request.Query, limit, ct ), ct );
    }

    private static Task<IReadOnlyList<PlaceMatch>> FilesAsync( EditingSession session, SearchRequest request, int limit, CancellationToken ct )
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult( SearchEverywhere.Files( LoadedBooks(), request.Query, limit ) );

        IEnumerable<( BookSide Side, Book Book )> LoadedBooks()
        {
            foreach ( var side in new[] { BookSide.Revision, BookSide.Original } )
            {
                if ( session.BookFor( side ) is { } book )
                {
                    yield return ( side, book );
                }
            }
        }
    }

    private static PlaceSearchProvider Changes( ReviewAnalysis review ) =>
        new( SearchCategory.Changes,
            ( session, request, limit, ct ) =>
        {
            ct.ThrowIfCancellationRequested();
            IReadOnlyList<PlaceMatch> results = review.Comparison is { } comparison
                ? SearchEverywhere.Changes( comparison.Changes, ChangeTypeText.Scope( session.Project.Options.Scope ), request.Query, limit )
                : [];
            return Task.FromResult( results );
        } );
}
