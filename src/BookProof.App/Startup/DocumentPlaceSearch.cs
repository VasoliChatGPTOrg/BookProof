using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.ReviewEngine;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App.Startup;

internal static class DocumentPlaceSearch
{
    internal static PlaceSearchProviders Compose( IEnumerable<PlaceSearchProvider> providers ) =>
        new( providers, category => UiText.Format( UiText.InvalidSearchRegistration, category ) );

    internal static void Register( IServiceCollection services )
    {
        services.AddSingleton( provider => Compose( provider.GetServices<PlaceSearchProvider>() ) );
        services.AddSingleton( provider => DocumentPlaceProviders.Text( provider.GetRequiredService<DocumentSearch>().FindAsync, FindResults.Location ) );
        services.AddSingleton<SearchText>( ( key, values ) => UiText.Format( UiText.Lookup( key ), values ) );
        services.AddSingleton( provider => DocumentPlaceProviders.Changes( provider.GetRequiredService<ReviewAnalysis>(), ChangeDescriptions.SearchLabel ) );
    }
}
