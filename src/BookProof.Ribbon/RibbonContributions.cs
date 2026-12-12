using System.Collections.Immutable;
using Vipl.BookProof.Core;

namespace Vipl.BookProof.Ribbon;

/// <summary>Group order is stable across installation order and independent of the priority used to fit a narrow screen.</summary>
public sealed class RibbonContributions
{
    private readonly ILookup<StudioRibbonTab, RibbonSection> _sections;

    public ImmutableArray<RibbonPage> Pages { get; }
    public ImmutableArray<ContextRibbonTab> ContextTabs { get; }

    public RibbonContributions( IEnumerable<ContextRibbonTab> tabs, IEnumerable<RibbonSection> sections, Func<StudioRibbonTab, string> invalidRegistration, IEnumerable<RibbonPage>? pages = null )
    {
        var registered = new HashSet<StudioRibbonTab>();
        var headers = pages?.ToArray() ?? [];
        foreach ( var page in headers )
        {
            if ( WorkspaceTabs.NormalizeRibbon( page.Tab ) != page.Tab || RibbonContext.Supports( page.Tab ) || !registered.Add( page.Tab ) )
            {
                throw new InvalidOperationException( invalidRegistration( page.Tab ) );
            }
        }
        var contexts = tabs.ToArray();
        var contributions = sections.ToArray();
        foreach ( var tab in contexts )
        {
            if ( !RibbonContext.Supports( tab.Tab ) || !registered.Add( tab.Tab ) )
            {
                throw new InvalidOperationException( invalidRegistration( tab.Tab ) );
            }
        }
        var groups = new HashSet<( StudioRibbonTab Tab, string Id )>();
        foreach ( var section in contributions )
        {
            if ( WorkspaceTabs.NormalizeRibbon( section.Tab ) != section.Tab || string.IsNullOrWhiteSpace( section.Id ) || !groups.Add( ( section.Tab, section.Id ) ) )
            {
                throw new InvalidOperationException( invalidRegistration( section.Tab ) );
            }
        }

        _sections = contributions.OrderBy( section => section.Order )
            .ThenBy( section => section.Id, StringComparer.Ordinal )
            .ToLookup( section => section.Tab );
        Pages = [ .. headers.Where( page => _sections.Contains( page.Tab ) )
            .OrderBy( page => page.Order )
            .ThenBy( page => page.Tab ) ];
        ContextTabs = [ .. contexts.Where( tab => _sections.Contains( tab.Tab ) )
            .OrderBy( tab => tab.Order )
            .ThenBy( tab => tab.Tab ) ];
    }

    public IEnumerable<RibbonSection> Sections( StudioRibbonTab tab ) => _sections[ tab ];
}
