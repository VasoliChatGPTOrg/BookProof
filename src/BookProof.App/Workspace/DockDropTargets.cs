namespace BookProof.App.Workspace;

/// <summary>
/// Where a dragged tool lands: the visible tab strip under the pointer, otherwise the workspace edge nearest to it,
/// and before the first tab whose header center lies right of the pointer.
/// </summary>
internal static class DockDropTargets
{
    private const double BottomDropFraction = .8;
    private const double LeftDropFraction = .2;
    private const double RightDropFraction = .7;

    /// <summary>The region for a drop at <paramref name="point"/> inside a workspace of <paramref name="size"/>.</summary>
    internal static DockRegion RegionAt( Point point, Size size, IEnumerable<( DockRegion Region, Rect Bounds )> visibleStrips )
    {
        foreach ( var ( region, bounds ) in visibleStrips )
        {
            if ( bounds.Contains( point ) )
                return region;
        }
        if ( point.Y > size.Height * BottomDropFraction )
            return DockRegion.Bottom;
        if ( point.X < size.Width * LeftDropFraction )
            return DockRegion.Left;
        if ( point.X > size.Width * RightDropFraction )
            return DockRegion.Right;
        return DockRegion.Bottom;
    }

    /// <summary>The insertion index among tab headers; a header without a known position does not stop the scan.</summary>
    internal static int InsertionIndex( double x, IEnumerable<Rect?> headers ) => headers.TakeWhile( header => header is not { } bounds || x > bounds.X + bounds.Width / 2 ).Count();
}
