using AngleSharp.Dom;

namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>
/// What a comparison says about the text of one side: where the rendered texts stand in the compared text, which parts of them differ from the
/// other side and where that one has more.
/// </summary>
public sealed class ComparedText( Comparison? comparison, BookSide side, bool showsDifferences )
{
    private readonly TextProjection? _projection = side == BookSide.Original ? comparison?.Before : comparison?.After;
    private readonly ( int Start, int End )[] _changes = showsDifferences && comparison is not null ? [ .. comparison.Changes.Select( change => side == BookSide.Original
        ? ( change.BeforeStart, change.BeforeStart + change.BeforeLength )
        : ( change.AfterStart, change.AfterStart + change.AfterLength ) ) ] : [];
    private ILookup<string, TextSegment>? _segmentsByPath;

    public Comparison? Comparison => comparison;

    public bool HasDifferences => _changes.Length > 0;

    /// <summary>The places where the other text has more; none while the differences are hidden.</summary>
    public ImmutableArray<ComparisonGap> Gaps { get; } = showsDifferences && comparison is not null ? [ .. comparison.Gaps( side ) ] : [];

    /// <summary>
    /// Finds the texts of a rendered document in the compared text. The document can have drafts that were typed after the comparison; the
    /// texts that these did not change keep their places until the next comparison has all of them (#739).
    /// </summary>
    public IReadOnlyDictionary<IText, TextSegment>? PlacesIn( string path, DesignDocument model )
    {
        if ( _projection?.Book.FindDocument( path )?.Dom.Body is not { } compared || ( model.Blocks is [ var first, .. ] ? first.Owner?.Body : null ) is not { } rendered )
            return null;
        _segmentsByPath ??= _projection.Segments.ToLookup( segment => segment.Document.Path, StringComparer.Ordinal );
        var segments = _segmentsByPath[ path ].ToDictionary( segment => segment.Node );
        var places = new Dictionary<IText, TextSegment>();
        Place( compared, rendered );
        return places;

        void Place( INode left, INode right )
        {
            if ( left is IText text && right is IText shown && text.Data == shown.Data && segments.TryGetValue( text, out var segment ) )
            {
                places.Add( shown, segment );
            }

            var ( before, after ) = ( left.ChildNodes, right.ChildNodes );
            var common = Math.Min( before.Length, after.Length );
            if ( before.Length == after.Length )
            {
                for ( var index = 0; index < common; index ++ )
                {
                    Place( before[ index ], after[ index ] );
                }
                return;
            }

            // A paragraph was inserted, split or removed here. Those before it and those after it are still the same.
            var start = 0;
            while ( start < common && Same( before[ start ], after[ start ] ) )
            {
                Place( before[ start ], after[ start ] );
                start ++;
            }
            for ( var end = 1; end <= common - start && Same( before[ before.Length - end ], after[ after.Length - end ] ); end ++ )
            {
                Place( before[ before.Length - end ], after[ after.Length - end ] );
            }
        }
    }

    private static bool Same( INode left, INode right ) => left.NodeType == right.NodeType && left.NodeName == right.NodeName && left.TextContent == right.TextContent;

    /// <summary>Where a rendered text stands in the compared text; null when it was edited after the comparison.</summary>
    public static int? StartOf( IText text, IReadOnlyDictionary<IText, TextSegment>? places ) =>
        places?.GetValueOrDefault( text ) is { } segment && segment.Node.Data == text.Data ? segment.Start : null;

    /// <summary>The parts of a rendered text, each with whether it differs from the other side.</summary>
    public IEnumerable<( string Text, bool Changed )> PartsOf( IText text, IReadOnlyDictionary<IText, TextSegment>? places )
    {
        var length = text.Data.Length;
        if ( length == 0 )
        {
            yield break;
        }

        var start = StartOf( text, places );
        var changes = start is { } from ? _changes.Where( change => change.End > from && change.Start < from + length ).ToArray() : [];
        if ( start is not { } origin || changes.Length == 0 )
        {
            yield return ( text.Data, false );
            yield break;
        }

        var cuts = new SortedSet<int> { 0, length };
        foreach ( var change in changes )
        {
            cuts.Add( Math.Max( change.Start - origin, 0 ) );
            cuts.Add( Math.Min( change.End - origin, length ) );
        }
        var previous = 0;
        foreach ( var cut in cuts.Skip( 1 ) )
        {
            yield return ( text.Data[ previous .. cut ], changes.Any( change => change.Start < origin + cut && change.End > origin + previous ) );
            previous = cut;
        }
    }
}
