using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.PrintModel;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Workspaces.Print;

/// <summary>Contributes the V17 page, typesetting and output tabs plus optional Validation (#442).</summary>
public sealed class PrintWorkspaceModule : IBookProofModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "workspace.print" ) );

    public void Register( IServiceCollection services )
    {
        foreach ( var layout in PrintRibbons.Layouts )
        {
            services.AddSingleton<WorkspaceRibbonFactory>( text => PrintRibbon.Create( layout, text ) );
        }
        services.AddSingleton( new WorkspaceDescriptor( WorkspaceKind.Print,
            WorkMode.Edit,
            StudioRibbonTab.PageLayout,
            [ .. PrintRibbons.Layouts.Select( layout => PrintRibbon.Tab( layout.Group ) ), StudioRibbonTab.View ],
            [ StudioRibbonTab.Validation ] ) );
    }
}
