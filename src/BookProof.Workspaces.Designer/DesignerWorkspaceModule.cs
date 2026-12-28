using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Workspaces.Designer;

/// <summary>Opens the Workspace tools beside View for custom layouts (#431, #709).</summary>
public sealed class DesignerWorkspaceModule : IBookProofModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "workspace.designer" ) );

    public void Register( IServiceCollection services ) => services.AddSingleton( new WorkspaceDescriptor( WorkspaceKind.Designer, WorkMode.Edit, StudioRibbonTab.Workspace, [ StudioRibbonTab.Home, StudioRibbonTab.Workspace, StudioRibbonTab.View ], [] ) );
}
