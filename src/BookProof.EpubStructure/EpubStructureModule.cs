using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.EpubStructure;

/// <summary>Each view binds its file operations to the revision that opened the naming dialog.</summary>
public sealed class EpubStructureModule : IBookProofModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "epub-structure" ) );

    public void Register( IServiceCollection services ) => services.AddScoped<ISessionParticipant<EditingSession>, EpubStructureSession>();
}
