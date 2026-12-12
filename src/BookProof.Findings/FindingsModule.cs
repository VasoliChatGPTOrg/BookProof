using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Findings;

/// <summary>One registry and one comparison and validation worker for each composed workspace.</summary>
public sealed class FindingsModule : IBookProofModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "findings" ) );

    public void Register( IServiceCollection services )
    {
        services.AddSingleton<FindingsRegistry>();
        services.TryAddSingleton( _ => new ReviewAnalysis() );
    }
}
