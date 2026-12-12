using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Workspaces.Designer;

/// <summary>Contributes the View tab used to design custom layouts (#431).</summary>
public sealed class DesignerWorkspaceModule : IBookProofModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "workspace.designer" ) );

    public void Register( IServiceCollection services ) => services.AddSingleton( new WorkspaceDescriptor( WorkspaceKind.Designer, WorkMode.Edit, StudioRibbonTab.View, [ StudioRibbonTab.View ], [] ) );
}
