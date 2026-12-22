using System.Resources;
using Avalonia.Styling;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Ribbon.Localization;
using Vipl.BookProof.Ribbon.Pages;
using Vipl.BookProof.Ribbon.Themes;
using Vipl.BookProof.UI.Themes;

namespace Vipl.BookProof.Ribbon;

/// <summary>Each edition supplies its own command set and resolves captions in the current interface language.</summary>
public sealed record RibbonCatalog( Func<string, string> Text, Func<IReadOnlySet<string>> Commands,
    Func<StudioRibbonTab, string> InvalidTab, Func<string, string> InvalidMenu, Func<string, string> InvalidPanel )
{
    public RibbonContributions Compose( IEnumerable<ContextRibbonTab> tabs, IEnumerable<RibbonSection> sections, IEnumerable<RibbonPage>? pages = null ) =>
        new( tabs, sections, InvalidTab, pages );

    /// <summary>Full Studio exposes contextual editor tabs and the optional commands that explain their absence.</summary>
    public void RegisterStudioPages( IServiceCollection services )
    {
        foreach ( var tab in ContextRibbons.Tabs( Text ) )
        {
            services.AddSingleton( tab );
        }
        foreach ( var group in ContextRibbons.Sections( Text ) )
        {
            services.AddSingleton( group );
        }
        services.AddSingleton<WorkspaceRibbonFactory>( ReferencesRibbon.Create );
        services.AddSingleton<WorkspaceRibbonFactory>( ValidationRibbons.Epub );
        services.AddSingleton<WorkspaceRibbonFactory>( ValidationRibbons.Validation );
        services.AddSingleton<WorkspaceRibbonFactory>( ProofingRibbon.Create );
        services.AddRibbonGroup( StudioRibbonTab.Reading, "dictionaries", 60, () => new( Text( "RibbonDictionaries" ), 3 )
        {
            CommandSurface = StudioCommandSurface.ReadingDictionaries
        } );
    }
}

/// <summary>Composes only the panels, actions and workspace pages installed for this product.</summary>
public sealed class RibbonModule : IBookProofModule, ILocalizedModule, IStyledModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "ribbon" ) );

    public ResourceManager Texts => RibbonText.Resources;

    public Styles CreateStyles() => new RibbonStyles();

    public void Register( IServiceCollection services )
    {
        services.AddSingleton<WorkspaceRibbonFactory>( provider =>
            provider.GetServices<WorkspaceDescriptor>().Select( workspace => workspace.Kind ).SequenceEqual( [ WorkspaceKind.Reading ] )
                ? ViewRibbon.Reader : ViewRibbon.Create );
        services.AddSingleton( provider =>
        {
            var catalog = provider.GetRequiredService<RibbonCatalog>();
            var ribbons = provider.GetServices<WorkspaceRibbonFactory>().Select( create => create( catalog.Text ) ).ToArray();
            return catalog.Compose( provider.GetServices<ContextRibbonTab>(),
                provider.GetServices<RibbonSection>().Concat( ribbons.SelectMany( ribbon => ribbon.Sections ) ),
                provider.GetServices<RibbonPage>().Concat( ribbons.Select( ribbon => ribbon.Page ) ) );
        } );
        services.AddSingleton( provider =>
        {
            var catalog = provider.GetRequiredService<RibbonCatalog>();
            var placements = provider.GetServices<MenuPlacementFactory>().Select( create => create( catalog.Text ) );
            return new ApplicationMenuLayout( provider.GetServices<ApplicationMenuSection>(),
                provider.GetServices<MenuPlacement>().Concat( placements ), catalog.Commands(), catalog.InvalidMenu );
        } );
        services.AddSingleton( provider =>
        {
            var catalog = provider.GetRequiredService<RibbonCatalog>();
            return new ToolPanelLayout( provider.GetServices<PanelDefinition>(), provider.GetServices<PanelPlacement>(),
                catalog.Commands(), catalog.InvalidPanel );
        } );
    }
}

public static class RibbonRegistration
{
    public static void AddRibbonGroup( this IServiceCollection services, StudioRibbonTab tab, string id, int order, Func<RibbonGroupContent> create ) =>
        services.AddSingleton( new RibbonSection( tab, id, order, create ) );
}
