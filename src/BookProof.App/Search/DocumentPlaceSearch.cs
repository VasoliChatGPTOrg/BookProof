using Microsoft.Extensions.DependencyInjection;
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
