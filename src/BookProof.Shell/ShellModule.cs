using Avalonia.Styling;
using System.Resources;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Shell.Status;
using Vipl.BookProof.Shell.Themes;

namespace Vipl.BookProof.Shell;

/// <summary>Each document view owns the lifetime of its workspace transitions.</summary>
public sealed class ShellModule : IBookProofModule, ILocalizedModule, IStyledModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "shell" ) );

    public ResourceManager Texts => ShellText.Resources;

    public Styles CreateStyles() => new ShellLayout();

    public void Register( IServiceCollection services )
    {
        services.AddScoped<ISessionParticipant<EditingSession>, ShellSession>();
        DocumentStatusFields.Register( services );
    }
}
