namespace Vipl.BookProof.App.Review.Overview;

internal readonly record struct OverviewRange( double Start, double End )
{
    internal double Center => ( Start + End ) / 2;

    internal double Distance( double position ) => position < Start ? Start - position : Math.Max( 0, position - End );

    internal static OverviewRange From( int start, int length, int total ) => new(
        Math.Clamp( start / Math.Max( 1d, total ), 0, 1 ),
        Math.Clamp( ( ( long ) start + length ) / Math.Max( 1d, total ), 0, 1 ) );
}

internal sealed record OverviewEntry( TextChange Change, OverviewRange Before, OverviewRange After, bool Reviewed );

internal readonly record struct OverviewBand( double Start, double End, bool Anchor, bool Reviewed );

/// <summary>Copies committed positions into view-only coordinates; drawing stays bounded even for dense comparisons.</summary>
internal sealed class ChangeOverviewData
{
    internal const int MaximumBandsPerSide = 512;

    internal static ChangeOverviewData Empty { get; } = new( [] );

    internal ImmutableArray<OverviewEntry> Entries { get; }
    internal ImmutableArray<OverviewBand> Before { get; }
    internal ImmutableArray<OverviewBand> After { get; }

    private ChangeOverviewData( ImmutableArray<OverviewEntry> entries )
    {
        Entries = entries;
        Before = Bands( entries, entry => entry.Before );
        After = Bands( entries, entry => entry.After );
    }

    internal static ChangeOverviewData Create( Comparison? comparison, IEnumerable<TextChange> visible, IReadOnlySet<string> reviewed ) => comparison is null ? Empty : new(
        [ .. visible.OrderBy( change => change.Number ).Select( change => new OverviewEntry( change,
            OverviewRange.From( change.BeforeStart, change.BeforeLength, comparison.Before.Text.Length ),
            OverviewRange.From( change.AfterStart, change.AfterLength, comparison.After.Text.Length ),
            reviewed.Contains( change.Fingerprint ) ) ) ] );

    internal OverviewEntry? Nearest( double position, bool original ) => Entries.MinBy( entry => ( original ? entry.Before : entry.After ).Distance( position ) );

    private static ImmutableArray<OverviewBand> Bands( ImmutableArray<OverviewEntry> entries, Func<OverviewEntry, OverviewRange> rangeOf )
    {
        var pending = new int[ MaximumBandsPerSide + 1 ];
        var reviewed = new int[ MaximumBandsPerSide + 1 ];
        var spans = new int[ MaximumBandsPerSide + 1 ];
        foreach ( var entry in entries )
        {
            var range = rangeOf( entry );
            var start = Math.Clamp( ( int ) ( range.Start * MaximumBandsPerSide ), 0, MaximumBandsPerSide - 1 );
            var end = Math.Clamp( ( int ) Math.Ceiling( range.End * MaximumBandsPerSide ), start + 1, MaximumBandsPerSide );
            var state = entry.Reviewed ? reviewed : pending;
            state[ start ] ++;
            state[ end ] --;
            if ( range.End > range.Start )
            {
                spans[ start ] ++;
                spans[ end ] --;
            }
        }

        var result = ImmutableArray.CreateBuilder<OverviewBand>();
        var ( pendingCount, reviewedCount, spanCount ) = ( 0, 0, 0 );
        for ( var index = 0; index < MaximumBandsPerSide; index ++ )
        {
            pendingCount += pending[ index ];
            reviewedCount += reviewed[ index ];
            spanCount += spans[ index ];
            if ( pendingCount + reviewedCount == 0 )
                continue;
            result.Add( new( index / ( double ) MaximumBandsPerSide, ( index + 1d ) / MaximumBandsPerSide, spanCount == 0, pendingCount == 0 ) );
        }

        return result.ToImmutable();
    }
}
