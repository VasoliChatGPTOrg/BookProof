using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Navigation;

/// <summary>Contributes book locations independently of the palette, comparison and editing commands.</summary>
public sealed class NavigationModule : IBookProofModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "navigation" ) );

    public void Register( IServiceCollection services )
    {
        services.AddSingleton<BookPlaces>();
        services.AddScoped<ISessionParticipant<EditingSession>, FindSession>();
        services.AddSingleton( provider => new PlaceSearchProvider( SearchCategory.Structure, provider.GetRequiredService<BookPlaces>().StructureAsync ) );
        services.AddSingleton( provider => new PlaceSearchProvider( SearchCategory.Files, provider.GetRequiredService<BookPlaces>().FilesAsync ) );
    }
}
