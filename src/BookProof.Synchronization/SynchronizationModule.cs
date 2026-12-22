using System.Resources;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Synchronization.Localization;

namespace Vipl.BookProof.Synchronization;

/// <summary>The synchronization policy follows the active editing session across workspace changes.</summary>
public sealed class SynchronizationModule : IBookProofModule, ILocalizedModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "synchronization" ) );

    public ResourceManager Texts => SynchronizationText.Resources;

    public void Register( IServiceCollection services ) => services.AddScoped<ISessionParticipant<EditingSession>, SynchronizationSession>();
}
