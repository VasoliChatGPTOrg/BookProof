using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Reading;

/// <summary>Reading tools are available to every workspace, even when the Reading layout is omitted.</summary>
public sealed class ReadingModule : IBookProofModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "reading" ) );

    public void Register( IServiceCollection services )
    {
        services.AddScoped<ISessionParticipant<EditingSession>, BookmarkSession>();
        services.AddScoped<ISessionParticipant<EditingSession>, AnnotationSession>();
    }
}
