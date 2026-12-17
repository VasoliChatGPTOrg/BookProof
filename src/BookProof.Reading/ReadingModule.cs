using System.Resources;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.DocumentSurfaces;
using Vipl.BookProof.Preferences;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Reading;

/// <summary>Reading tools are available to every workspace, even when the Reading layout is omitted.</summary>
public sealed class ReadingModule : IBookProofModule, ILocalizedModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "reading" ) );

    public ResourceManager Texts => ReadingText.Resources;

    public void Register( IServiceCollection services )
    {
        services.AddSingleton( new PanelDefinition( "bookmarks", () => ReadingText.RibbonBookmarks ) );
        services.AddSingleton( new PanelDefinition( "annotations", () => ReadingText.RibbonAnnotations ) );
        services.AddSingleton( provider =>
        {
            var preferences = provider.GetRequiredService<IWorkspacePreferences>();
            return new ReadingPreferenceStore( preferences.PathFor( "reading.json" ) );
        } );
        services.AddSingleton<IPresentationCommands, ReadingPreferenceCommands>();
        services.AddScoped<ISessionParticipant<EditingSession>, BookmarkSession>();
        services.AddScoped<ISessionParticipant<EditingSession>, AnnotationSession>();
    }
}
