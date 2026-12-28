using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Workspaces.BookStructure;

/// <summary>Contributes the Structure entry tab beside EPUB with shared validation and optional editing tools. It opens with the structure of the book below the text (#463).</summary>
public sealed class StructureWorkspaceModule : IBookProofModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "workspace.structure" ) );

    public void Register( IServiceCollection services ) => services.AddSingleton( new WorkspaceDescriptor( WorkspaceKind.Structure,
        WorkMode.Edit,
        StudioRibbonTab.Structure,
        [ StudioRibbonTab.Structure, StudioRibbonTab.Epub, StudioRibbonTab.Validation, StudioRibbonTab.View ],
        [ StudioRibbonTab.Home, StudioRibbonTab.Insert, StudioRibbonTab.References, StudioRibbonTab.Proofing ],
        EditingArrangement.Validation )
    {
        Panes = [ "module-structure" ]
    } );
}
