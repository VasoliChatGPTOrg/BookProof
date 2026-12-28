using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Workspaces.Accessibility;

/// <summary>
/// Contributes the Validation entry tab with shared proofing and EPUB tools. It opens with the structure of the book, which shows the reading order
/// and the elements of a document, and with Problems, which lists the findings of the accessibility audit (#421).
/// </summary>
public sealed class AccessibilityWorkspaceModule : IBookProofModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "workspace.accessibility" ) );

    public void Register( IServiceCollection services ) => services.AddSingleton( new WorkspaceDescriptor( WorkspaceKind.Accessibility,
        WorkMode.Edit,
        StudioRibbonTab.Validation,
        [ StudioRibbonTab.Home, StudioRibbonTab.Validation, StudioRibbonTab.Structure, StudioRibbonTab.Proofing, StudioRibbonTab.Epub, StudioRibbonTab.View ],
        [],
        EditingArrangement.Validation )
    {
        Panes = [ "module-structure", WorkspaceDockingState.ValidationPane ]
    } );
}
