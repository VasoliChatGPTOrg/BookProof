using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App.Status;

internal static class DocumentStatusFields
{
    internal static void Register( IServiceCollection services )
    {
        services.AddSingleton( provider => new StatusContributions( provider.GetServices<StatusContribution>(),
            id => UiText.Format( UiText.InvalidStatusRegistration, id ) ) );
        services.AddSingleton( new StatusContribution( "StudioStatusReviewed", StatusPosition.BeforeMessage, 10, StudioClasses.StatusReviewed,
            context => context.Progress is { } counts ? UiText.Format( UiText.StatusReviewedOfTotal, counts.Reviewed, counts.Total ) : null ) );
        services.AddSingleton( new StatusContribution( "StudioStatusLanguage", StatusPosition.BeforePosition, 10, StudioClasses.StatusLanguage,
            context => context.Language ) );
    }
}
