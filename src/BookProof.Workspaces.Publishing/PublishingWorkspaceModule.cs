using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Workspaces.Publishing;

/// <summary>Contributes the publishing entry tab and shared validation (#600).</summary>
public sealed class PublishingWorkspaceModule : IBookProofModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "workspace.publishing" ) );

    public void Register( IServiceCollection services )
    {
        services.AddSingleton<WorkspaceRibbonFactory>( PublishingRibbon.Create );
        services.AddSingleton( new WorkspaceDescriptor( WorkspaceKind.Publishing,
            WorkMode.Edit,
            StudioRibbonTab.Publishing,
            [ StudioRibbonTab.Publishing, StudioRibbonTab.Epub, StudioRibbonTab.Validation, StudioRibbonTab.View ],
            [ StudioRibbonTab.Proofing ] ) );
    }
}
