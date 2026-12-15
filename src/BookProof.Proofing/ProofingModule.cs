using System.Resources;
using Microsoft.Extensions.DependencyInjection;

namespace Vipl.BookProof.Proofing;

/// <summary>Every workspace can navigate the same check while keeping a separate view of the findings.</summary>
public sealed class ProofingModule : IBookProofModule, ILocalizedModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "proofing" ) );

    public ResourceManager Texts => ProofingText.Resources;

    public void Register( IServiceCollection services ) => services.AddScoped<ISessionParticipant<EditingSession>, ProofingSession>();
}
