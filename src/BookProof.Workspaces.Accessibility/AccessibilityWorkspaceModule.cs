using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Workspaces.Accessibility;

/// <summary>Contributes the accessible editing layout. Shared checks remain available through the command router in other workspaces.</summary>
public sealed class AccessibilityWorkspaceModule : IBookProofModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "workspace.accessibility" ) );

    public void Register( IServiceCollection services ) => services.AddSingleton( new WorkspaceDescriptor( WorkspaceKind.Accessibility,
        WorkMode.Edit,
        StudioRibbonTab.Validation,
        [ StudioRibbonTab.Validation, StudioRibbonTab.Proofing, StudioRibbonTab.Epub, StudioRibbonTab.View ],
        [],
        EditingArrangement.Validation ) );
}
