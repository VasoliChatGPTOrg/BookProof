using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App.Shell.Ribbon;

internal static class ApplicationMenu
{
    internal static void Register( IServiceCollection services )
    {
        services.AddSingleton( new ApplicationMenuSection( "workspace", 50, () => UiText.Workspace ) );
        services.AddSingleton( provider => new ApplicationMenuLayout(
            provider.GetServices<ApplicationMenuSection>(),
            provider.GetServices<MenuPlacement>().Concat( provider.GetServices<MenuPlacementFactory>().Select( create => create( UiText.Lookup ) ) ),
            StudioCommandCatalog.Definitions.Select( command => command.Id ).ToHashSet( StringComparer.Ordinal ),
            id => UiText.Format( UiText.InvalidMenuRegistration, id ) ) );
    }
}
