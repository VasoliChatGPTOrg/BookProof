using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.App.Shell.Ribbon;

/// <summary>Controls are created by the current editor, so every placement uses the same command and selection routing.</summary>
internal delegate Button SmallRibbonButton( string id, string label, string icon, bool checkable = false );

internal sealed record RibbonButtons( Func<string, string, string, Button> Large, SmallRibbonButton Small, Func<string, string, string, Button> Icon );

internal sealed record ContextRibbonTab( StudioRibbonTab Tab, int Order, Func<string> Title );

internal sealed record RibbonSection( StudioRibbonTab Tab, string Id, int Order, Func<RibbonButtons, RibbonGroup> Create );

/// <summary>Group order is stable across installation order and independent of the priority used to fit a narrow screen.</summary>
internal sealed class RibbonContributions
{
    private readonly ILookup<StudioRibbonTab, RibbonSection> _sections;

    internal ImmutableArray<ContextRibbonTab> ContextTabs { get; }

    public RibbonContributions( IEnumerable<ContextRibbonTab> tabs, IEnumerable<RibbonSection> sections )
    {
        var registered = new HashSet<StudioRibbonTab>();
        var contexts = tabs.ToArray();
        var contributions = sections.ToArray();
        foreach ( var tab in contexts )
        {
            if ( tab.Tab is not ( StudioRibbonTab.Table or StudioRibbonTab.Image or StudioRibbonTab.Link or StudioRibbonTab.Footnote or StudioRibbonTab.Source ) || !registered.Add( tab.Tab ) )
            {
                throw Invalid( tab.Tab );
            }
        }
        var groups = new HashSet<( StudioRibbonTab Tab, string Id )>();
        foreach ( var section in contributions )
        {
            if ( WorkspaceTabs.NormalizeRibbon( section.Tab ) != section.Tab || string.IsNullOrWhiteSpace( section.Id ) || !groups.Add( ( section.Tab, section.Id ) ) )
            {
                throw Invalid( section.Tab );
            }
        }

        _sections = contributions.OrderBy( section => section.Order )
            .ThenBy( section => section.Id, StringComparer.Ordinal )
            .ToLookup( section => section.Tab );
        ContextTabs = [ .. contexts.Where( tab => _sections.Contains( tab.Tab ) )
            .OrderBy( tab => tab.Order )
            .ThenBy( tab => tab.Tab ) ];
    }

    internal IEnumerable<RibbonGroup> CreateGroups( StudioRibbonTab tab, RibbonButtons buttons ) =>
        _sections[ tab ].Select( section => section.Create( buttons ) );

    private static InvalidOperationException Invalid( StudioRibbonTab tab ) => new( UiText.Format( UiText.InvalidRibbonRegistration, tab ) );
}

/// <summary>Presentation is present even when a smaller edition only explains why a command cannot run.</summary>
internal sealed class RibbonModule : IBookProofModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "ribbon" ) );

    public void Register( IServiceCollection services )
    {
        ContextRibbons.Register( services );
        ReferencesRibbon.Register( services );
        services.AddSingleton<RibbonContributions>();
    }
}

internal static class RibbonRegistration
{
    internal static void AddRibbonGroup( this IServiceCollection services, StudioRibbonTab tab, string id, int order, Func<RibbonButtons, RibbonGroup> create ) =>
        services.AddSingleton( new RibbonSection( tab, id, order, create ) );
}
