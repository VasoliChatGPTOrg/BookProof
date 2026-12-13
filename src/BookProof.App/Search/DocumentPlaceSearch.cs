using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Navigation;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App.Search;

internal static class DocumentPlaceSearch
{
    internal static PlaceSearchProviders Compose( IEnumerable<PlaceSearchProvider> providers ) =>
        new( providers, category => UiText.Format( UiText.InvalidSearchRegistration, category ) );

    internal static void Register( IServiceCollection services )
    {
        services.AddSingleton( provider => Compose( provider.GetServices<PlaceSearchProvider>() ) );
        services.AddSingleton( provider => Text( provider.GetRequiredService<DocumentSearch>() ) );
        services.AddSingleton<SearchText>( ( key, values ) => UiText.Format( UiText.Lookup( key ), values ) );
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
