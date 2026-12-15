using static Vipl.BookProof.References.CslVocabulary;

namespace Vipl.BookProof.References;

/// <summary>
/// One rendered cite of a cluster: its output with the cite's affixes, the plain text of the first names it rendered (null when
/// it rendered none or suppressed them), and its output without those names, rendered only when a collapsed group needs it.
/// </summary>
internal sealed record CslClusterCite( CslCiteState State, List<CslSegment> Segments, string? Names, Func<List<CslSegment>> WithoutNames );

/// <summary>
/// Joins the cites of a citation cluster as CSL 1.0.2 "Cite Grouping" and "Cite Collapsing" specify. Cite grouping, which
/// cite-group-delimiter or collapse="year" turns on, moves cites with the same rendered names together in the order of the
/// group's first cite; collapse="year" then renders the names only for a group's first cite. collapse="citation-number" joins
/// runs of consecutive citation numbers.
/// </summary>
internal static class CslCiteGrouping
{
    private const string DefaultCiteGroupDelimiter = ", ";
    private const string CollapsedRangeDelimiter = "–";
    private const int MinimumCollapsedRun = 3;

    internal static List<CslSegment> Join( CslElement citation, string? delimiter, List<CslClusterCite> cites, IReadOnlyDictionary<string, int> numbers )
    {
        var collapse = citation[ "collapse" ];
        if ( collapse == CitationNumber )
            return CollapseNumbers( citation, delimiter, cites, numbers );
        var groupDelimiter = citation[ "cite-group-delimiter" ];
        if ( collapse != YearCollapse && groupDelimiter is null )
            return CslOutput.Join( cites.Select( cite => cite.Segments ), delimiter );
        return JoinGroups( cites, delimiter, groupDelimiter ?? DefaultCiteGroupDelimiter, citation[ "after-collapse-delimiter" ] ?? delimiter, collapse == YearCollapse );
    }

    /// <summary>
    /// Joins the cite groups with the layout delimiter, or after a collapsed group with the after-collapse delimiter. Within a group
    /// the cite-group delimiter separates the cites; in a collapsed group the after-collapse delimiter follows a cite with a
    /// locator instead, so that the locator is not read as another year, as the reference implementation does.
    /// </summary>
    private static List<CslSegment> JoinGroups( List<CslClusterCite> cites, string? delimiter, string groupDelimiter, string? afterCollapse, bool collapseYears )
    {
        var output = new List<CslSegment>();
        var collapsedBefore = false;
        foreach ( var group in Groups( cites ) )
        {
            var piece = new List<CslSegment>();
            for ( var index = 0; index < group.Count; index ++ )
            {
                var cite = group[ index ];
                var segments = collapseYears && index > 0 ? cite.WithoutNames() : cite.Segments;
                if ( CslOutput.IsEmpty( segments ) )
                    continue;
                if ( piece.Count > 0 )
                {
                    Delimit( piece, collapseYears && group[ index - 1 ].State.Cite.Locator is not null ? afterCollapse : groupDelimiter );
                }
                piece.AddRange( segments );
            }
            if ( piece.Count == 0 )
                continue;
            if ( output.Count > 0 )
            {
                Delimit( output, collapsedBefore ? afterCollapse : delimiter );
            }
            output.AddRange( piece );
            collapsedBefore = collapseYears && group.Count > 1;
        }
        return output;
    }

    private static void Delimit( List<CslSegment> output, string? delimiter )
    {
        if ( !string.IsNullOrEmpty( delimiter ) )
        {
            output.Add( new( delimiter ) );
        }
    }

    /// <summary>The cites with the same names, in the order of each group's first cite; a cite without names stands alone.</summary>
    private static List<List<CslClusterCite>> Groups( List<CslClusterCite> cites )
    {
        var groups = new List<List<CslClusterCite>>();
        var byNames = new Dictionary<string, List<CslClusterCite>>( StringComparer.Ordinal );
        foreach ( var cite in cites )
        {
            if ( cite.Names is { } names && byNames.TryGetValue( names, out var group ) )
            {
                group.Add( cite );
                continue;
            }
            group = [ cite ];
            groups.Add( group );
            if ( cite.Names is not null )
            {
                byNames[ cite.Names ] = group;
            }
        }
        return groups;
    }

    /// <summary>
    /// With collapse="citation-number", three or more consecutive numbers without locator or affixes render as the first and
    /// last cite around an en dash.
    /// </summary>
    private static List<CslSegment> CollapseNumbers( CslElement citation, string? delimiter, List<CslClusterCite> cites, IReadOnlyDictionary<string, int> numbers )
    {
        var afterCollapse = citation[ "after-collapse-delimiter" ] ?? delimiter;
        var output = new List<CslSegment>();
        var collapsedBefore = false;
        var start = 0;
        while ( start < cites.Count )
        {
            var end = start;
            while ( end + 1 < cites.Count && Collapsible( end ) && Collapsible( end + 1 ) && NumberOf( end + 1 ) == NumberOf( end ) + 1 )
            {
                end ++;
            }
            var collapsed = end - start + 1 >= MinimumCollapsedRun;
            var piece = collapsed ? [ .. cites[ start ].Segments, new( CollapsedRangeDelimiter ), .. cites[ end ].Segments ] : cites[ start ].Segments;
            if ( output.Count > 0 && !CslOutput.IsEmpty( piece ) )
            {
                Delimit( output, collapsedBefore ? afterCollapse : delimiter );
            }
            output.AddRange( piece );
            collapsedBefore = collapsed;
            start = collapsed ? end + 1 : start + 1;
        }
        return output;

        bool Collapsible( int index ) => cites[ index ].State.Cite is { Locator: null, Prefix: null, Suffix: null };

        int NumberOf( int index ) => numbers[ cites[ index ].State.Cite.ItemId ];
    }
}
