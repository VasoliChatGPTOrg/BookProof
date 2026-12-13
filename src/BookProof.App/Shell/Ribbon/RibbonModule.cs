using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Ribbon.Pages;

namespace Vipl.BookProof.App.Shell.Ribbon;

/// <summary>Presentation is present even when a smaller edition only explains why a command cannot run.</summary>
internal sealed class RibbonModule : IBookProofModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "ribbon" ) );

    public void Register( IServiceCollection services )
    {
        ApplicationMenu.Register( services );
        ToolPanels.Register( services );
        foreach ( var tab in ContextRibbons.Tabs( UiText.Lookup ) )
        {
            services.AddSingleton( tab );
        }
        foreach ( var group in ContextRibbons.Sections( UiText.Lookup ) )
        {
            services.AddSingleton( group );
        }
        services.AddSingleton<WorkspaceRibbonFactory>( ReferencesRibbon.Create );
        services.AddSingleton<WorkspaceRibbonFactory>( ValidationRibbons.Epub );
        services.AddSingleton<WorkspaceRibbonFactory>( ValidationRibbons.Validation );
        services.AddSingleton<WorkspaceRibbonFactory>( ProofingRibbon.Create );
        services.AddSingleton<WorkspaceRibbonFactory>( ViewRibbon.Create );
        services.AddSingleton( provider =>
        {
            var ribbons = provider.GetServices<WorkspaceRibbonFactory>().Select( create => create( UiText.Lookup ) ).ToArray();
            return Compose( provider.GetServices<ContextRibbonTab>(),
                provider.GetServices<RibbonSection>().Concat( ribbons.SelectMany( ribbon => ribbon.Sections ) ),
                provider.GetServices<RibbonPage>().Concat( ribbons.Select( ribbon => ribbon.Page ) ) );
        } );
    }

    internal static RibbonContributions Compose( IEnumerable<ContextRibbonTab> tabs, IEnumerable<RibbonSection> sections, IEnumerable<RibbonPage>? pages = null ) =>
        new( tabs, sections, tab => UiText.Format( UiText.InvalidRibbonRegistration, tab ), pages );
}

internal static class RibbonRegistration
{
    internal static void AddRibbonGroup( this IServiceCollection services, StudioRibbonTab tab, string id, int order, Func<RibbonGroupContent> create ) =>
        services.AddSingleton( new RibbonSection( tab, id, order, create ) );
}
