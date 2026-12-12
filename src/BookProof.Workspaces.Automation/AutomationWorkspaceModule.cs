using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Workspaces.Automation;

/// <summary>Contributes the automation entry tab, shared validation and optional EPUB tools (#598).</summary>
public sealed class AutomationWorkspaceModule : IBookProofModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "workspace.automation" ) );

    public void Register( IServiceCollection services ) => services.AddSingleton( new WorkspaceDescriptor( WorkspaceKind.Automation,
        WorkMode.Edit,
        StudioRibbonTab.Automation,
        [ StudioRibbonTab.Automation, StudioRibbonTab.Validation, StudioRibbonTab.View ],
        [ StudioRibbonTab.Epub ] ) );
}
