using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App.Shell.Ribbon;

/// <summary>Checks the active modules' contributions against the commands in this edition.</summary>
internal static class ToolPanels
{
    internal static void Register( IServiceCollection services )
    {
        services.AddSingleton( provider => new ToolPanelLayout(
            provider.GetServices<PanelDefinition>(),
            provider.GetServices<PanelPlacement>(),
            StudioCommandCatalog.Definitions.Select( command => command.Id ).ToHashSet( StringComparer.Ordinal ),
            id => UiText.Format( UiText.InvalidPanelRegistration, id ) ) );
    }
}
