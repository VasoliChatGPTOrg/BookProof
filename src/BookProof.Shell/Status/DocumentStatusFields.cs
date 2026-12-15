using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Shell.Status;

internal static class DocumentStatusFields
{
    internal static void Register( IServiceCollection services )
    {
        services.AddSingleton( provider => new StatusContributions( provider.GetServices<StatusContribution>(),
            id => ControlsText.Format( ShellText.InvalidStatusRegistration, id ) ) );
        services.AddSingleton( new StatusContribution( "StudioStatusReviewed", StatusPosition.BeforeMessage, 10, StudioClasses.StatusReviewed,
            context => context.Progress is { } counts ? ControlsText.Format( ShellText.StatusReviewedOfTotal, counts.Reviewed, counts.Total ) : null ) );
        services.AddSingleton( new StatusContribution( "StudioStatusLanguage", StatusPosition.BeforePosition, 10, StudioClasses.StatusLanguage,
            context => context.Language ) );
    }
}
