using System.Resources;
using Avalonia.Styling;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Navigation.Themes;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Navigation;

/// <summary>Contributes book locations independently of the palette, comparison and editing commands.</summary>
public sealed class NavigationModule : IBookProofModule, ILocalizedModule, IStyledModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "navigation" ) );

    public ResourceManager Texts => NavigationText.Resources;

    public Styles CreateStyles() => new NavigationLayout();

    public void Register( IServiceCollection services )
    {
        services.AddSingleton<PanelDefinition>( new PanelDefinition<NotesPanel, Control>( "notes", () => NavigationText.RibbonNotes,
            panel => new( panel.Build() ) ) );
        services.AddSingleton<BookPlaces>();
        services.AddScoped<ISessionParticipant<EditingSession>, FindSession>();
        services.AddSingleton( provider => new PlaceSearchProvider( SearchCategory.Structure, provider.GetRequiredService<BookPlaces>().StructureAsync ) );
        services.AddSingleton( provider => new PlaceSearchProvider( SearchCategory.Files, provider.GetRequiredService<BookPlaces>().FilesAsync ) );
    }
}
