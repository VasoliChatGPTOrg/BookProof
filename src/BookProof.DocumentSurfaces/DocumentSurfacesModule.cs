using System.Resources;
using Avalonia.Styling;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.DocumentSurfaces.Themes;

namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>Each document view resolves its own tab strip.</summary>
public sealed class DocumentSurfacesModule : IBookProofModule, ILocalizedModule, IStyledModule, IEditorCommandSource
{
    public ModuleDescriptor Descriptor { get; } = new( new( "document-surfaces" ) );

    public IEnumerable<string> EditorContextCommands =>
    [
        .. DocumentFlowCommands.EditorContextCommands,
        .. DocumentViewCommands.Preferences.Select( entry => entry.Id ),
        .. DocumentViewCommands.Wrap.Select( entry => entry.Id ),
        .. DocumentViewCommands.Defaults.Select( entry => entry.Id )
    ];

    public ResourceManager Texts => DocumentSurfacesText.Resources;

    public Styles CreateStyles() => new DocumentSurfacesStyles();

    public void Register( IServiceCollection services )
    {
        services.AddScoped<ISessionParticipant<EditingSession>, DocumentSurfacesSession>();
        services.AddSingleton<IPresentationCommands, FitWidthCommands>();
    }
}
