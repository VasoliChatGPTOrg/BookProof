using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Workspaces.Compare;

/// <summary>Contributes the comparison layout and its optional validation and editing tabs.</summary>
public sealed class CompareWorkspaceModule : IBookProofModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "workspace.compare" ) );

    public void Register( IServiceCollection services )
    {
        services.AddSingleton<MenuPlacementFactory>( text => new MenuPlacement( "workspace", "mode-compare", 10, () => text( "RibbonStartComparison" ) ) );
        services.AddSingleton<WorkspaceRibbonFactory>( CompareRibbon.Create );
        services.AddSingleton( WorkspaceCatalog.LegacyLayout( WorkMode.Compare ) );
    }
}
