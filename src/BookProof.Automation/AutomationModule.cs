using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Automation;

/// <summary>The same plan lifecycle applies to every workspace displaying this document.</summary>
public sealed class AutomationModule : IBookProofModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "automation" ) );

    public void Register( IServiceCollection services ) => services.AddScoped<ISessionParticipant<EditingSession>, AutomationSession>();
}
