using System.Resources;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Workspaces.Compare.Localization;

namespace Vipl.BookProof.Workspaces.Compare;

/// <summary>Contributes the comparison layout and its optional validation and editing tabs.</summary>
public sealed class CompareWorkspaceModule : IBookProofModule, ILocalizedModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "workspace.compare" ) );

    public ResourceManager Texts => CompareWorkspaceText.Resources;

    public void Register( IServiceCollection services )
    {
        services.AddSingleton<MenuPlacementFactory>( text => new MenuPlacement( "workspace", "mode-compare", 10, () => text( "RibbonStartComparison" ) ) );
        services.AddSingleton<WorkspaceRibbonFactory>( CompareRibbon.Create );
        services.AddSingleton( WorkspaceCatalog.LegacyLayout( WorkMode.Compare ) with
        {
            Tabs = [ StudioRibbonTab.Home, StudioRibbonTab.Compare, StudioRibbonTab.Proofing, StudioRibbonTab.Format, StudioRibbonTab.View ]
        } );
    }
}
