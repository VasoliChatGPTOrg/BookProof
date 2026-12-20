using System.Resources;
using Avalonia.Styling;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Publishing.Themes;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Publishing;

/// <summary>Publication readiness is independent of the optional print engine and validation providers.</summary>
public sealed class PublishingModule : IBookProofModule, ILocalizedModule, IStyledModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "publishing" ) );

    public ResourceManager Texts => PublishingText.Resources;

    public Styles CreateStyles() => new PublishingLayout();

    public void Register( IServiceCollection services )
    {
        services.AddSingleton<PanelDefinition>( new PanelDefinition<PublicationPanel, Control>( "publication", () => PublishingText.RibbonPublication,
            panel => new( panel.Build() ) ) );
        // The host supplies its live session and command capabilities when it builds the panel.
    }
}
