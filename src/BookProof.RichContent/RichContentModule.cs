using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.RichContent;

/// <summary>Rich content actions are available in every workspace that can edit an XHTML source.</summary>
public sealed class RichContentModule : IBookProofModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "rich-content" ) );

    public void Register( IServiceCollection services ) => services.AddScoped<ISessionParticipant<EditingSession>, RichContentSession>();
}
