using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Synchronization;

/// <summary>The synchronization policy follows the active editing session across workspace changes.</summary>
public sealed class SynchronizationModule : IBookProofModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "synchronization" ) );

    public void Register( IServiceCollection services ) => services.AddScoped<ISessionParticipant<EditingSession>, SynchronizationSession>();
}
