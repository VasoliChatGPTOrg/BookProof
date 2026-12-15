using System.Resources;
using Microsoft.Extensions.DependencyInjection;

namespace Vipl.BookProof.Reading;

/// <summary>Reading tools are available to every workspace, even when the Reading layout is omitted.</summary>
public sealed class ReadingModule : IBookProofModule, ILocalizedModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "reading" ) );

    public ResourceManager Texts => ReadingText.Resources;

    public void Register( IServiceCollection services )
    {
        services.AddScoped<ISessionParticipant<EditingSession>, BookmarkSession>();
        services.AddScoped<ISessionParticipant<EditingSession>, AnnotationSession>();
    }
}
