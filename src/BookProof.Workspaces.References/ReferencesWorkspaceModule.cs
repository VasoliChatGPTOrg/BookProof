using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Workspaces.References;

/// <summary>
/// Contributes the references tools and optional Insert and Home tabs. It opens with the notes, the index and the sources of the book beside
/// the text (#421, #467).
/// </summary>
public sealed class ReferencesWorkspaceModule : IBookProofModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "workspace.references" ) );

    public void Register( IServiceCollection services ) => services.AddSingleton( new WorkspaceDescriptor( WorkspaceKind.References, WorkMode.Edit, StudioRibbonTab.References,
        [ StudioRibbonTab.References, StudioRibbonTab.View ],
        [ StudioRibbonTab.Home, StudioRibbonTab.Insert ] )
    {
        Panes = [ "notes", "module-index", "module-sources" ]
    } );
}
