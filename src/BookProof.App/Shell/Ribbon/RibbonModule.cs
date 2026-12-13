using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App.Shell.Ribbon;

/// <summary>Presentation is present even when a smaller edition only explains why a command cannot run.</summary>
internal sealed class RibbonModule : IBookProofModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "ribbon" ) );

    public void Register( IServiceCollection services )
    {
        ApplicationMenu.Register( services );
        ToolPanels.Register( services );
        ContextRibbons.Register( services );
        ReferencesRibbon.Register( services );
        AutomationRibbon.Register( services );
        services.AddSingleton( provider =>
        {
            var workspaces = provider.GetServices<WorkspaceRibbonFactory>().Select( create => create( UiText.Lookup ) ).ToArray();
            return Compose( provider.GetServices<ContextRibbonTab>(),
                provider.GetServices<RibbonSection>().Concat( workspaces.SelectMany( workspace => workspace.Sections ) ),
                provider.GetServices<RibbonPage>().Concat( workspaces.Select( workspace => workspace.Page ) ) );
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
