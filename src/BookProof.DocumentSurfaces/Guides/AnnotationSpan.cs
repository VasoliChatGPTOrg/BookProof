namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>The part of an annotation shown in one Design block, as offsets in the block's text.</summary>
public readonly record struct AnnotationSpan( ReadingAnnotation Annotation, int BlockIndex, int Start, int End )
{
    /// <summary>
    /// The block ranges of a resource's annotations in a Design model, with the text typed into it so far. An annotation whose text is
    /// gone has no span; one that crosses blocks has a span in each.
    /// </summary>
    internal static IEnumerable<AnnotationSpan> Project( DesignDocument model, IEnumerable<ReadingAnnotation> annotations )
    {
        string? source = null;
        foreach ( var annotation in annotations )
        {
            var place = ReadingAnnotations.Resolve( annotation, source ??= model.CurrentSource );
            if ( place.State == BookmarkState.Missing )
                continue;
            if ( model.TextAtCurrentSource( place.Offset ) is not { } start || model.TextAtCurrentSource( place.Offset + place.Length ) is not { } end )
                continue;
            for ( var block = start.Block; block <= end.Block; block ++ )
            {
                var from = block == start.Block ? start.TextOffset : 0;
                var to = block == end.Block ? end.TextOffset : model.Blocks[ block ].TextContent.Length;
                if ( to > from )
                {
                    yield return new( annotation, block, from, to );
                }
            }
        }
    }
}
