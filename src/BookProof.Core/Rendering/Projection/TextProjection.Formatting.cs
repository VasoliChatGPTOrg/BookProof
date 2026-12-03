namespace Vipl.BookProof.Core;

public sealed partial class TextProjection
{
    internal ImmutableHashSet<ProjectedValue<TextStyle>> FormattingAt( TextToken token ) => CoverageAt<TextStyle>( token, segment => [ segment.Style ] );

    internal ImmutableHashSet<ProjectedValue<SourceOwnerPart>> DeclaredStylesAt( TextToken token ) => CoverageAt( token, segment => SourceOwnerParts.Styles( segment.Node.ParentElement ) );

    internal ImmutableHashSet<ProjectedValue<SourceOwnerPart>> SemanticsAt( TextToken token ) => CoverageAt( token, segment => SourceOwnerParts.Semantics( segment.Node.ParentElement ) );

    /// <summary>Normalizes coverage across adjacent text nodes, so an inert wrapper does not create a change.</summary>
    private ImmutableHashSet<ProjectedValue<T>> CoverageAt<T>( TextToken token, Func<TextSegment, IEnumerable<T>> values ) where T : notnull
    {
        var ranges = new List<ProjectedValue<T>>();
        for ( var index = Math.Max( 0, SegmentIndexAt( token.Start ) ); index < Segments.Count && Segments[ index ].Start < token.End; index ++ )
        {
            var segment = Segments[ index ];
            var start = Math.Max( token.Start, segment.Start );
            var end = Math.Min( token.End, segment.Start + segment.Length );
            if ( start >= end )
                continue;
            foreach ( var value in values( segment ) )
            {
                ranges.Add( new( start - token.Start, end - start, value ) );
            }
        }

        return ProjectedCoverage.Merge( ranges );
    }
}
