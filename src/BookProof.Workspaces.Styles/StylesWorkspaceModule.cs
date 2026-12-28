using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Workspaces.Styles;

/// <summary>
/// Contributes the Styles entry tab and optional Home ribbon. It opens with the style gallery, the classes of the book and, in front, the Inspector,
/// whose CSS tab explains the cascade of the selected paragraph (#421).
/// </summary>
public sealed class StylesWorkspaceModule : IBookProofModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "workspace.styles" ) );

    public void Register( IServiceCollection services ) => services.AddSingleton( new WorkspaceDescriptor( WorkspaceKind.Styles, WorkMode.Edit, StudioRibbonTab.Styles, [ StudioRibbonTab.Styles, StudioRibbonTab.Design, StudioRibbonTab.Format, StudioRibbonTab.View ], [ StudioRibbonTab.Home ] )
    {
        Panes = [ "styles", "module-style-inventory", WorkspaceDockingState.InspectorPane ]
    } );
}
