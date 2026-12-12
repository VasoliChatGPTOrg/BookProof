using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Workspaces.Accessibility;

/// <summary>Contributes the Validation entry tab with shared proofing and EPUB tools.</summary>
public sealed class AccessibilityWorkspaceModule : IBookProofModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "workspace.accessibility" ) );

    public void Register( IServiceCollection services ) => services.AddSingleton( new WorkspaceDescriptor( WorkspaceKind.Accessibility, WorkMode.Edit, StudioRibbonTab.Validation,
        [ StudioRibbonTab.Validation, StudioRibbonTab.Proofing, StudioRibbonTab.Epub, StudioRibbonTab.View ],
        [],
        EditingArrangement.Validation ) );
}
