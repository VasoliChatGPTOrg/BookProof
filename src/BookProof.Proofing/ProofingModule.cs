using System.Resources;
using Avalonia.Styling;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Proofing.Themes;

namespace Vipl.BookProof.Proofing;

/// <summary>Every workspace can navigate the same check while keeping a separate view of the findings.</summary>
public sealed class ProofingModule : IBookProofModule, ILocalizedModule, IStyledModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "proofing" ) );

    public ResourceManager Texts => ProofingText.Resources;

    public Styles CreateStyles() => new ProofingLayout();

    public void Register( IServiceCollection services ) => services.AddScoped<ISessionParticipant<EditingSession>, ProofingSession>();
}
