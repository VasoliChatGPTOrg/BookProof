using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Workspaces.Review;

/// <summary>Offers shared validation beside proofing and keeps editing tools available on demand.</summary>
public sealed class ReviewWorkspaceModule : IBookProofModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "workspace.review" ) );

    public void Register( IServiceCollection services ) => services.AddSingleton( WorkspaceCatalog.For( WorkspaceKind.Review ) );
}
