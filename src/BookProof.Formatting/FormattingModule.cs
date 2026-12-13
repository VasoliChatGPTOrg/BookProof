using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Formatting;

/// <summary>Both hosts supply the typing delay and a low-priority dispatch on their editor thread.</summary>
public interface IDraftStyleScheduler
{
    Task WaitAsync( CancellationToken cancellation );

    Task<bool> DispatchAsync( Func<bool> apply );
}

public sealed class FormattingModule : IBookProofModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "formatting" ) );

    public void Register( IServiceCollection services ) => services.AddScoped<ISessionParticipant<EditingSession>, DraftStyleOptimizer>();
}
