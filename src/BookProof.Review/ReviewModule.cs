using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Review;

/// <summary>Review decisions and previews belong to the active book session.</summary>
public sealed class ReviewModule : IBookProofModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "review" ) );

    public void Register( IServiceCollection services ) => services.AddScoped<ISessionParticipant<EditingSession>, ReviewSession>();
}
