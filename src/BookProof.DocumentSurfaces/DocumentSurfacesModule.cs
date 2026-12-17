using System.Resources;
using Avalonia.Styling;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.DocumentSurfaces.Themes;

namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>Each document view resolves its own tab strip.</summary>
public sealed class DocumentSurfacesModule : IBookProofModule, ILocalizedModule, IStyledModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "document-surfaces" ) );

    public ResourceManager Texts => DocumentSurfacesText.Resources;

    public Styles CreateStyles() => new DocumentSurfacesStyles();

    public void Register( IServiceCollection services )
    {
        services.AddScoped<ISessionParticipant<EditingSession>, DocumentSurfacesSession>();
        services.AddSingleton<IPresentationCommands, FitWidthCommands>();
    }
}
