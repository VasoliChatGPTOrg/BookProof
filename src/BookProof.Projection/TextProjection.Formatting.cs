namespace Vipl.BookProof.Projection;

public sealed partial class TextProjection
{
    /// <summary>Compares coverage inside matching tokens without exposing the projection’s source nodes.</summary>
    public bool SameFormatting( TextToken token, TextProjection other, TextToken matched ) => FormattingAt( token ).SetEquals( other.FormattingAt( matched ) );

    public bool SameDeclaredStyles( TextToken token, TextProjection other, TextToken matched ) => DeclaredStylesAt( token ).SetEquals( other.DeclaredStylesAt( matched ) );

    public bool SameSemantics( TextToken token, TextProjection other, TextToken matched ) => SemanticsAt( token ).SetEquals( other.SemanticsAt( matched ) );

    private ImmutableHashSet<ProjectedValue<TextStyle>> FormattingAt( TextToken token ) => CoverageAt<TextStyle>( token, segment => [ segment.Style ] );

    private ImmutableHashSet<ProjectedValue<SourceOwnerPart>> DeclaredStylesAt( TextToken token ) => CoverageAt( token, segment => SourceOwnerParts.Styles( segment.Node.ParentElement ) );

    private ImmutableHashSet<ProjectedValue<SourceOwnerPart>> SemanticsAt( TextToken token ) => CoverageAt( token, segment => SourceOwnerParts.Semantics( segment.Node.ParentElement ) );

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
            ranges.AddRange( values( segment ).Select( value => new ProjectedValue<T>( start - token.Start, end - start, value ) ) );
        }

        return ProjectedCoverage.Merge( ranges );
    }
}
