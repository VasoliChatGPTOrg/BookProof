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
/// runs of consecutive citation numbers. Issue #687 (transferred #391 open point): collapse="year-suffix" also renders only the
/// year suffix of a cite whose year repeats the cite before it in the group, joined by the year-suffix delimiter, and
/// "year-suffix-ranged" joins three or more consecutive suffixes into a range, as with citation numbers.
/// </summary>
internal static class CslCiteGrouping
{
    private const string DefaultCiteGroupDelimiter = ", ";
    private const string CollapsedRangeDelimiter = "–";
    private const int MinimumCollapsedRun = 3;

    internal static List<CslSegment> Join( CslElement citation, string? delimiter, List<CslClusterCite> cites, IReadOnlyDictionary<string, int> numbers,
        IReadOnlyDictionary<string, string> yearSuffixes )
    {
        var collapse = citation[ "collapse" ];
        if ( collapse == CitationNumber )
            return CollapseNumbers( citation, delimiter, cites, numbers );
        var groupDelimiter = citation[ "cite-group-delimiter" ];
        var collapseYears = collapse is YearCollapse or YearSuffixCollapse or YearSuffixRangedCollapse;
        if ( !collapseYears && groupDelimiter is null )
            return CslOutput.Join( cites.Select( cite => cite.Segments ), delimiter );
        var suffixes = collapse is YearSuffixCollapse or YearSuffixRangedCollapse
            ? new YearSuffixCollapsing( yearSuffixes, citation[ "year-suffix-delimiter" ] ?? delimiter, collapse == YearSuffixRangedCollapse )
            : null;
        return JoinGroups( cites, delimiter, groupDelimiter ?? DefaultCiteGroupDelimiter, citation[ "after-collapse-delimiter" ] ?? delimiter, collapseYears, suffixes );
    }

    /// <summary>The year suffixes of the cited items, the delimiter between suffixes and whether consecutive suffixes form a range.</summary>
    private sealed record YearSuffixCollapsing( IReadOnlyDictionary<string, string> Suffixes, string? Delimiter, bool Ranged )
    {
        /// <summary>
        /// The year a cite renders without its names, as the text before its year suffix, or null where it has no suffix, a
        /// locator or affixes, so that it is never shortened.
        /// </summary>
        internal string? YearOf( CslClusterCite cite )
        {
            if ( cite.State.Cite is not { Locator: null, Prefix: null, Suffix: null } || !Suffixes.TryGetValue( cite.State.Cite.ItemId, out var suffix ) )
                return null;
            var text = CslOutput.PlainText( cite.WithoutNames() );
            return text.EndsWith( suffix, StringComparison.Ordinal ) ? text[ .. ^ suffix.Length ] : null;
        }

        /// <summary>The position of a suffix in the sequence a, b, … z, aa, …, from 1.</summary>
        internal int Ordinal( CslClusterCite cite ) => Suffixes[ cite.State.Cite.ItemId ].Aggregate( 0, ( value, letter ) => value * SuffixAlphabet + letter - 'a' + 1 );
    }

    /// <summary>One cite of a group as it is joined: its output and whether it is only its year suffix.</summary>
    private readonly record struct GroupedCite( CslClusterCite Cite, List<CslSegment> Segments, bool SuffixOnly );

    private const int SuffixAlphabet = 26;

    /// <summary>
    /// Joins the cite groups with the layout delimiter, or after a collapsed group with the after-collapse delimiter. Within a group
    /// the cite-group delimiter separates the cites; in a collapsed group the after-collapse delimiter follows a cite with a
    /// locator instead, so that the locator is not read as another year, as the reference implementation does.
    /// </summary>
    private static List<CslSegment> JoinGroups( List<CslClusterCite> cites, string? delimiter, string groupDelimiter, string? afterCollapse, bool collapseYears,
        YearSuffixCollapsing? suffixes )
    {
        var output = new List<CslSegment>();
        var collapsedBefore = false;
        foreach ( var group in Groups( cites ) )
        {
            var grouped = Grouped( group, collapseYears, suffixes );
            var piece = new List<CslSegment>();
            for ( var index = 0; index < grouped.Count; index ++ )
            {
                var ( _, segments, suffixOnly ) = grouped[ index ];
                if ( piece.Count > 0 )
                {
                    Delimit( piece, suffixOnly ? suffixes!.Delimiter : collapseYears && grouped[ index - 1 ].Cite.State.Cite.Locator is not null ? afterCollapse : groupDelimiter );
                }
                piece.AddRange( segments );
                if ( suffixes is not { Ranged: true } )
                    continue;
                var end = RangeEnd( grouped, index, suffixes );
                if ( end - index + 1 < MinimumCollapsedRun )
                    continue;

                piece.Add( new( CollapsedRangeDelimiter ) );
                piece.Add( new( suffixes.Suffixes[ grouped[ end ].Cite.State.Cite.ItemId ] ) );
                index = end;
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

    /// <summary>
    /// The cites of a group with their output: the first with its names, the others without them where years collapse, and only
    /// the year suffix of a cite whose year repeats the cite before it where suffixes collapse. Empty output is left out.
    /// </summary>
    private static List<GroupedCite> Grouped( List<CslClusterCite> group, bool collapseYears, YearSuffixCollapsing? suffixes )
    {
        var grouped = new List<GroupedCite>();
        for ( var index = 0; index < group.Count; index ++ )
        {
            var cite = group[ index ];
            if ( index > 0 && suffixes?.YearOf( cite ) is { } year && year == suffixes.YearOf( group[ index - 1 ] ) )
            {
                grouped.Add( new( cite, [ new( suffixes.Suffixes[ cite.State.Cite.ItemId ] ) ], true ) );
                continue;
            }
            var segments = collapseYears && index > 0 ? cite.WithoutNames() : cite.Segments;
            if ( !CslOutput.IsEmpty( segments ) )
            {
                grouped.Add( new( cite, segments, false ) );
            }
        }
        return grouped;
    }

    /// <summary>The last cite of the run of consecutive year suffixes that starts at a cite with a suffix; the cite itself when none follows.</summary>
    private static int RangeEnd( List<GroupedCite> grouped, int start, YearSuffixCollapsing suffixes )
    {
        if ( suffixes.YearOf( grouped[ start ].Cite ) is null )
            return start;
        var end = start;
        while ( end + 1 < grouped.Count && grouped[ end + 1 ].SuffixOnly && suffixes.Ordinal( grouped[ end + 1 ].Cite ) == suffixes.Ordinal( grouped[ end ].Cite ) + 1 )
        {
            end ++;
        }
        return end;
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
