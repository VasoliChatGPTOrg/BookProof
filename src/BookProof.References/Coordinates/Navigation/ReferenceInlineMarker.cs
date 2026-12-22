namespace Vipl.BookProof.References;

/// <summary>
/// A canonical label standing at a place of a committed revision document, for drawing beside the text in Code and Design (#608
/// "display optional inline/status reference markers", #686 "inline Design/Code markers"). <see cref="Offset"/> is the source offset
/// where an exported marker of the coordinate would be written. <see cref="Ambiguous"/> is a label that another coordinate of the
/// scheme repeats or that has other readings: it is shown as uncertain, never hidden and never resolved by a guess. A coordinate
/// that is unplaced, missing or changed in the revision has no place and therefore no marker.
/// </summary>
internal readonly record struct ReferenceInlineMarker( int Offset, string Scheme, string Label, bool Ambiguous )
{
    /// <summary>The markers of one document in source order; labels at the same offset keep the order of their schemes in the library.</summary>
    internal static ImmutableArray<ReferenceInlineMarker> In( IEnumerable<ReferenceMap> maps, string path ) => [ .. maps
        .SelectMany( map => map.Extents
            .Where( extent => extent.Start.Path == path )
            .Select( extent => new ReferenceInlineMarker( extent.MarkerOffset, map.Scheme.Id, map.Scheme.Format( extent.Coordinate.Label ), extent.Ambiguous ) ) )
        .OrderBy( marker => marker.Offset ) ];
}
