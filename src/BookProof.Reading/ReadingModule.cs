using System.Resources;
using Avalonia.Styling;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.DocumentSurfaces;
using Vipl.BookProof.Preferences;
using Vipl.BookProof.Reading.Themes;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Reading;

/// <summary>Reading tools are available to every workspace, even when the Reading layout is omitted.</summary>
public sealed class ReadingModule : IBookProofModule, ILocalizedModule, IStyledModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "reading" ) );

    public ResourceManager Texts => ReadingText.Resources;

    public Styles CreateStyles() => new ReadingLayout();

    public void Register( IServiceCollection services )
    {
        services.AddSingleton<PanelDefinition>( new PanelDefinition<ReadingTools, Control>( "bookmarks", () => ReadingText.RibbonBookmarks,
            reader => new( reader.BookmarksPanelContent(), _ => reader.ShowBookmarks() ) ) );
        services.AddSingleton<PanelDefinition>( new PanelDefinition<ReadingTools, Control>( "annotations", () => ReadingText.RibbonAnnotations,
            reader => new( reader.AnnotationsPanelContent(), reader.RefreshAnnotations ) ) );
        services.AddSingleton( provider =>
        {
            var preferences = provider.GetRequiredService<IWorkspacePreferences>();
            return new ReadingPreferenceStore( preferences.PathFor( "reading.json" ) );
        } );
        services.AddSingleton( provider => new InkBrushStore( provider.GetRequiredService<IWorkspacePreferences>().PathFor( "ink.json" ) ) );
        services.AddSingleton<IPresentationCommands, ReadingPreferenceCommands>();
        services.AddScoped<ISessionParticipant<EditingSession>, BookmarkSession>();
        services.AddScoped<ISessionParticipant<EditingSession>, AnnotationSession>();
    }
}
