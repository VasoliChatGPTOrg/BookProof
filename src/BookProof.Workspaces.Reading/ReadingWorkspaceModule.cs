using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Workspaces.Reading;

/// <summary>Contributes the Reading arrangement and annotation tools (#441).</summary>
public sealed class ReadingWorkspaceModule : IBookProofModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "workspace.reading" ) );

    public void Register( IServiceCollection services )
    {
        services.AddSingleton<WorkspaceRibbonFactory>( ReadingRibbon.Create );
        services.AddSingleton<WorkspaceRibbonFactory>( ReadingRibbon.Annotations );
        services.AddSingleton( new WorkspaceDescriptor( WorkspaceKind.Reading,
            WorkMode.Edit,
            StudioRibbonTab.Reading,
            [ StudioRibbonTab.Reading, StudioRibbonTab.Annotations, StudioRibbonTab.View ],
            [],
            EditingArrangement.Reading ) );
    }
}
