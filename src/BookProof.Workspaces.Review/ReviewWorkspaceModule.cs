using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Workspaces.Review;

/// <summary>
/// Contributes proofing with shared Validation and the shared Home ribbon. It opens with the contents of the book, the comments and, in front
/// of them, the proofing findings (#420).
/// </summary>
public sealed class ReviewWorkspaceModule : IBookProofModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "workspace.review" ) );

    public void Register( IServiceCollection services ) => services.AddSingleton( new WorkspaceDescriptor( WorkspaceKind.Review,
        WorkMode.Edit,
        StudioRibbonTab.Proofing,
        [ StudioRibbonTab.Home, StudioRibbonTab.Proofing, StudioRibbonTab.Validation, StudioRibbonTab.Format, StudioRibbonTab.View ],
        [ StudioRibbonTab.Styles, StudioRibbonTab.References, StudioRibbonTab.Epub ],
        EditingArrangement.Proofreading )
    {
        Panes = [ "book", "annotations", "issues" ]
    } );
}
