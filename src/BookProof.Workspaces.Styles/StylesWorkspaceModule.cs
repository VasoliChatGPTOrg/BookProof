using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Workspaces.Styles;

/// <summary>Contributes the Styles entry tab and optional Home ribbon.</summary>
public sealed class StylesWorkspaceModule : IBookProofModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "workspace.styles" ) );

    public void Register( IServiceCollection services ) => services.AddSingleton( new WorkspaceDescriptor( WorkspaceKind.Styles, WorkMode.Edit, StudioRibbonTab.Styles, [ StudioRibbonTab.Styles, StudioRibbonTab.Design, StudioRibbonTab.View ], [ StudioRibbonTab.Home ] ) );
}
