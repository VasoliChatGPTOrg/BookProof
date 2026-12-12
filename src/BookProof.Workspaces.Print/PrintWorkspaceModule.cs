using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Workspaces.Print;

/// <summary>Contributes the V17 page, typesetting and output tabs plus optional Validation (#442).</summary>
public sealed class PrintWorkspaceModule : IBookProofModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "workspace.print" ) );

    public void Register( IServiceCollection services ) => services.AddSingleton( new WorkspaceDescriptor( WorkspaceKind.Print,
        WorkMode.Edit,
        StudioRibbonTab.PageLayout,
        [ StudioRibbonTab.PageLayout, StudioRibbonTab.Typesetting, StudioRibbonTab.Preparation, StudioRibbonTab.BookMatter, StudioRibbonTab.PrintOutput, StudioRibbonTab.View ],
        [ StudioRibbonTab.Validation ] ) );
}
