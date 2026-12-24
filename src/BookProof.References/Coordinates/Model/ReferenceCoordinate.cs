using System.Runtime.CompilerServices;

namespace Vipl.BookProof.References;

/// <summary>
/// A labelled unit of one scheme in the revision text: where Kant's page A51 or Stephanus 514a begins. Anchor is the #383 stable anchor
/// of the unit's first characters, so a point coordinate is a milestone at Anchor.Start and the unit runs to the next coordinate of its
/// scheme in reading order; End, when given, anchors the unit's last characters and makes it an explicit range. A coordinate without an
/// anchor records a label known to exist whose place is not known yet. Alternatives are other readings of an uncertain label, such as an
/// OCR marker that reads A51 or A57; the coordinate is found under each of them and reported as uncertain. Provenance (#607) states
/// whether the label was observed in a scan, inferred or verified, with its evidence; null for a label defined without capture. Side
/// (#609) is the project text the anchors belong to: the editable revision, or the read-only original, which an anchor names without
/// changing a byte, so two editions or a text and its translation can carry the same canonical labels. Two coordinates are equal when
/// every field and the alternatives, in order, are equal.
/// </summary>
public sealed record ReferenceCoordinate( Guid Id, string Scheme, ReferenceLabel Label, CitationAnchor? Anchor = null, CitationAnchor? End = null )
{
    public ImmutableArray<ReferenceLabel> Alternatives { get; init; } = [];
    public ReferenceProvenance? Provenance { get; init; }
    public BookSide Side { get; init; } = BookSide.Revision;

    /// <summary>The label and its alternative readings.</summary>
    public IEnumerable<ReferenceLabel> Readings() => Alternatives.IsDefault ? [ Label ] : Alternatives.Prepend( Label );

    public bool Equals( ReferenceCoordinate? other ) => other is not null && Id == other.Id && Scheme == other.Scheme && Label == other.Label &&
        Anchor == other.Anchor && End == other.End && ContentEquality.Same( Alternatives, other.Alternatives ) && Provenance == other.Provenance &&
        Side == other.Side;

    public override int GetHashCode() => HashCode.Combine( Id, Scheme, Label, Anchor, End, ContentEquality.Hash( Alternatives ), Provenance, Side );

    internal long HistoryBytes => Unsafe.SizeOf<Guid>() + sizeof( int ) + CitationLibrary.TextBytes( Scheme ) + Label.HistoryBytes + AnchorBytes( Anchor ) + AnchorBytes( End ) +
        ( Alternatives.IsDefault ? 0 : Alternatives.Sum( label => label.HistoryBytes ) ) + ( Provenance?.HistoryBytes ?? 0 );

    private static long AnchorBytes( CitationAnchor? anchor ) => anchor is null ? 0 : sizeof( int ) + CitationLibrary.TextBytes( anchor.Path, anchor.ElementId, anchor.Text );
}

/// <summary>Where a coordinate's anchors are in the revision; the first unresolved anchor of a range decides.</summary>
public enum ReferenceCoordinateStatus
{
    Resolved,

    /// <summary>The coordinate has no anchor: its label is known, its place is not.</summary>
    Unplaced,

    /// <summary>The anchor's element ID is in no spine document.</summary>
    Missing,

    /// <summary>The anchored text was edited away.</summary>
    TextChanged,

    /// <summary>The anchor's element ID or text occurs more than once where it was looked for.</summary>
    Ambiguous
}

/// <summary>
/// A coordinate as the revision places it. Duplicate marks a label that another coordinate of the same scheme also has; Uncertain a
/// coordinate with alternative readings. Neither changes the coordinate; the reader or a later command decides.
/// </summary>
public sealed record ReferenceCoordinateState( ReferenceCoordinate Coordinate, ReferenceCoordinateStatus Status, CitationAnchorResolution? Start = null,
    CitationAnchorResolution? End = null )
{
    public bool Duplicate { get; private init; }

    public bool Uncertain => !Coordinate.Alternatives.IsDefaultOrEmpty;

    internal static ReferenceCoordinateState Place( Book text, ReferenceCoordinate coordinate, bool duplicate )
    {
        if ( coordinate.Anchor is not { } anchor )
        {
            return new( coordinate, ReferenceCoordinateStatus.Unplaced )
            {
                Duplicate = duplicate
            };
        }

        var start = CitationAnchors.Resolve( text, anchor );
        var end = coordinate.End is { } last ? CitationAnchors.Resolve( text, last ) : null;
        var unresolved = start.Status != CitationAnchorStatus.Resolved ? start.Status : end?.Status ?? CitationAnchorStatus.Resolved;
        var status = unresolved switch
        {
            CitationAnchorStatus.Resolved => ReferenceCoordinateStatus.Resolved,
            CitationAnchorStatus.Missing => ReferenceCoordinateStatus.Missing,
            CitationAnchorStatus.TextChanged => ReferenceCoordinateStatus.TextChanged,
            _ => ReferenceCoordinateStatus.Ambiguous
        };
        return new( coordinate, status, start, end )
        {
            Duplicate = duplicate
        };
    }
}
