namespace Vipl.BookProof.Ribbon;

public enum RibbonGroupSize
{
    Full, Compact, Collapsed
}

/// <summary>Width measurements come from the current theme, font and input mode of the rendering host.</summary>
public interface IRibbonGroupMetrics
{
    int Priority { get; }

    double WidthFor( RibbonGroupSize size );
}

public readonly record struct RibbonGroupPlacement( RibbonGroupSize Size, bool InOverflow = false );

/// <summary>Sizes and overflow membership in original ribbon order, independent of the UI toolkit.</summary>
public sealed record RibbonLayout( double Width, IReadOnlyList<RibbonGroupPlacement> Groups )
{
    /// <summary>The active tab remains visible next to the caption buttons, even before More tabs has a measured width.</summary>
    public static double ActiveTabLimit( double width, double identity, double actions, double? overflow, double captionWidth )
    {
        var reserved = identity + actions;
        if ( overflow is { } measured )
        {
            reserved += Math.Max( measured, captionWidth );
        }
        return Math.Max( 0, width - reserved );
    }

    /// <summary>Reduce lower priority groups first, breaking ties from the right. Measure overflow only if needed.</summary>
    public static RibbonLayout Fit( IReadOnlyList<IRibbonGroupMetrics> groups, double availableWidth, double gap, Func<double> overflowWidth )
    {
        var placements = new RibbonGroupPlacement[ groups.Count ];
        var total = gap * Math.Max( 0, groups.Count - 1 ) + groups.Sum( group => group.WidthFor( RibbonGroupSize.Full ) );
        if ( total <= availableWidth )
            return new( total, placements );

        var order = Enumerable.Range( 0, groups.Count )
            .OrderByDescending( index => groups[ index ].Priority )
            .ThenByDescending( index => index )
            .ToArray();
        foreach ( var size in new[] { RibbonGroupSize.Compact, RibbonGroupSize.Collapsed } )
        {
            foreach ( var index in order )
            {
                var group = groups[ index ];
                var saving = group.WidthFor( placements[ index ].Size ) - group.WidthFor( size );
                if ( saving <= 0 )
                    continue;
                placements[ index ] = new( size );
                total -= saving;
                if ( total <= availableWidth )
                    return new( total, placements );
            }
        }

        // Keep at least one group in the strip. Moving a group also removes its adjacent gap.
        if ( groups.Count <= 1 )
            return new( availableWidth, placements );

        total += overflowWidth() + gap;
        foreach ( var index in order.SkipLast( 1 ) )
        {
            total -= groups[ index ].WidthFor( placements[ index ].Size ) + gap;
            placements[ index ] = new( RibbonGroupSize.Collapsed, true );
            if ( total <= availableWidth )
                break;
        }
        return new( Math.Min( availableWidth, total ), placements );
    }
}
