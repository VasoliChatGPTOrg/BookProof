using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Workspaces.Compare;

/// <summary>Contributes the comparison layout and its optional validation and editing tabs.</summary>
public sealed class CompareWorkspaceModule : IBookProofModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "workspace.compare" ) );

    public void Register( IServiceCollection services ) => services.AddSingleton( WorkspaceCatalog.LegacyLayout( WorkMode.Compare ) );
}
