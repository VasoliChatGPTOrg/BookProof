using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Workspaces.Publishing;

/// <summary>Contributes the publishing entry tab and shared validation (#600). It opens with the readiness of the publication (#420).</summary>
public sealed class PublishingWorkspaceModule : IBookProofModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "workspace.publishing" ) );

    public void Register( IServiceCollection services )
    {
        services.AddSingleton<WorkspaceRibbonFactory>( PublishingRibbon.Create );
        services.AddSingleton( new WorkspaceDescriptor( WorkspaceKind.Publishing,
            WorkMode.Edit,
            StudioRibbonTab.Publishing,
            [ StudioRibbonTab.Home, StudioRibbonTab.Publishing, StudioRibbonTab.Epub, StudioRibbonTab.Validation, StudioRibbonTab.View ],
            [ StudioRibbonTab.Proofing ] )
        {
            Panes = [ "publication" ]
        } );
    }
}
