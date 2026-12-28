using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Workspaces.Automation;

/// <summary>Contributes the automation entry tab, shared validation and optional EPUB tools (#598). It opens with the plan (#421).</summary>
public sealed class AutomationWorkspaceModule : IBookProofModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "workspace.automation" ) );

    public void Register( IServiceCollection services )
    {
        services.AddSingleton<WorkspaceRibbonFactory>( AutomationRibbon.Create );
        services.AddSingleton( new WorkspaceDescriptor( WorkspaceKind.Automation,
            WorkMode.Edit,
            StudioRibbonTab.Automation,
            [ StudioRibbonTab.Home, StudioRibbonTab.Automation, StudioRibbonTab.Validation, StudioRibbonTab.View ],
            [ StudioRibbonTab.Epub ] )
        {
            Panes = [ "automation" ]
        } );
    }
}
