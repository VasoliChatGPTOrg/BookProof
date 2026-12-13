using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.SourceEditing;

/// <summary>Source commands follow the active document in one editor view.</summary>
public sealed class SourceEditingModule : IBookProofModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "source-editing" ) );

    public void Register( IServiceCollection services ) => services.AddScoped<ISessionParticipant<EditingSession>, SourceEditingSession>();
}
