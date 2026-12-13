using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Shell;

/// <summary>Each document view owns the lifetime of its workspace transitions.</summary>
public sealed class ShellModule : IBookProofModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "shell" ) );

    public void Register( IServiceCollection services ) => services.AddScoped<ISessionParticipant<EditingSession>, ShellSession>();
}
