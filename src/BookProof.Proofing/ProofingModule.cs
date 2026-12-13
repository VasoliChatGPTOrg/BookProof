using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Proofing;

/// <summary>Every workspace can navigate the same check while keeping a separate view of the findings.</summary>
public sealed class ProofingModule : IBookProofModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "proofing" ) );

    public void Register( IServiceCollection services ) => services.AddScoped<ISessionParticipant<EditingSession>, ProofingSession>();
}
