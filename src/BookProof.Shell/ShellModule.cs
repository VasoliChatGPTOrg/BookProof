using System.Resources;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Shell.Status;

namespace Vipl.BookProof.Shell;

/// <summary>Each document view owns the lifetime of its workspace transitions.</summary>
public sealed class ShellModule : IBookProofModule, ILocalizedModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "shell" ) );

    public ResourceManager Texts => ShellText.Resources;

    public void Register( IServiceCollection services )
    {
        services.AddScoped<ISessionParticipant<EditingSession>, ShellSession>();
        DocumentStatusFields.Register( services );
    }
}
