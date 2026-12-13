using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>Each document view resolves its own tab strip.</summary>
public sealed class DocumentSurfacesModule : IBookProofModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "document-surfaces" ) );

    public void Register( IServiceCollection services ) => services.AddScoped<ISessionParticipant<EditingSession>, DocumentSurfacesSession>();
}
