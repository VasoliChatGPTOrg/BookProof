namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>The part of an annotation shown in one Design block, as offsets in the block's text.</summary>
public readonly record struct AnnotationSpan( ReadingAnnotation Annotation, int BlockIndex, int Start, int End )
{
    /// <summary>
    /// The block ranges of a resource's annotations in a Design model built from its current source. An annotation whose text is
    /// gone has no span; one that crosses blocks has a span in each.
    /// </summary>
    internal static IEnumerable<AnnotationSpan> Project( DesignDocument model, BookSide side, string path, IEnumerable<ReadingAnnotation> annotations )
    {
        string? source = null;
        foreach ( var annotation in annotations )
        {
            var place = ReadingAnnotations.Resolve( annotation, source ??= model.Source );
            if ( place.State == BookmarkState.Missing )
                continue;
            var start = model.LocationAtSource( side, path, place.Offset );
            var end = model.LocationAtSource( side, path, place.Offset + place.Length );
            if ( start.BlockIndex is not { } first || end.BlockIndex is not { } last )
                continue;
            for ( var block = first; block <= last; block ++ )
            {
                var from = block == first ? start.TextOffset : 0;
                var to = block == last ? end.TextOffset : model.Blocks[ block ].TextContent.Length;
                if ( to > from )
                {
                    yield return new( annotation, block, from, to );
                }
            }
        }
    }
}
