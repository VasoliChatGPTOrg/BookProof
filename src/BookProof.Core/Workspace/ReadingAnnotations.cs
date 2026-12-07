namespace Vipl.BookProof.Core;

/// <summary>How an annotation marks its text: a background color, an underline, or a highlight with a note.</summary>
public enum AnnotationKind
{
    Highlight, Underline, Note
}

/// <summary>Where annotation notes appear beside the reading text.</summary>
public enum AnnotationMargin
{
    None, Left, Right, Both
}

/// <summary>
/// A reader's mark on a source range of one book resource. It belongs to the project, never to the book's markup: Excerpt is the
/// marked text used to find the range again after edits, as for bookmarks.
/// </summary>
public sealed record ReadingAnnotation( string Id, AnnotationKind Kind, string Color, BookSide Side, string Path, int Offset, int Length, string Excerpt, string? Note )
{
    /// <summary>The name of the book the annotation was made in; it is shown only while that book is open.</summary>
    public string? Book { get; init; }
}

/// <summary>Display options of the reader's annotations, saved with the project.</summary>
public sealed record AnnotationDisplay( bool Shown = true, AnnotationMargin Margin = AnnotationMargin.Right, double MarginWidth = AnnotationDisplay.DefaultMarginWidth )
{
    /// <summary>The color the next highlight or note is made in; an underline keeps its own default unless one is chosen.</summary>
    public string? Color { get; init; }

    private const double DefaultMarginWidth = 180;
    public const double MinimumMarginWidth = 80;
    public const double MaximumMarginWidth = 480;

    internal static AnnotationDisplay Restore( AnnotationDisplay? saved ) => saved is null ? new() : saved with
    {
        Margin = Enum.IsDefined( saved.Margin ) ? saved.Margin : AnnotationMargin.Right,
        MarginWidth = double.IsFinite( saved.MarginWidth ) ? Math.Clamp( saved.MarginWidth, MinimumMarginWidth, MaximumMarginWidth ) : DefaultMarginWidth,
        Color = saved.Color is { } color && ReadingAnnotations.Colors.Contains( color ) ? color : null
    };
}

/// <summary>The part of an annotation shown in one Design block, as offsets in the block's text.</summary>
public readonly record struct AnnotationSpan( ReadingAnnotation Annotation, int BlockIndex, int Start, int End );

/// <summary>Creates, finds, edits and maintains reading annotations without touching the book.</summary>
public static class ReadingAnnotations
{
    /// <summary>The color names an annotation may use; each names a theme resource.</summary>
    public static ImmutableArray<string> Colors { get; } = [ "yellow", "green", "blue", "pink" ];

    /// <summary>Annotations listed for a search before the rest are counted only.</summary>
    public const int MaximumListed = 500;

    /// <summary>A mark on a nonempty source range; an empty range cannot be annotated.</summary>
    public static ReadingAnnotation Create( AnnotationKind kind, string color, BookSide side, string path, string source, int start, int end, string? note, string? book )
    {
        var offset = Math.Clamp( Math.Min( start, end ), 0, source.Length );
        var length = Math.Min( Math.Abs( end - start ), source.Length - offset );
        if ( length == 0 || !Enum.IsDefined( kind ) || !Colors.Contains( color ) )
        {
            throw new InvalidDataException( ErrorText.SelectTextToAnnotate );
        }

        return new( Guid.NewGuid().ToString( "N" ), kind, color, side, path, offset, length, source.Substring( offset, length ), Normalize( note ) )
        {
            Book = book
        };
    }

    /// <summary>Where an annotation's text is now, with the same certainty states as bookmarks.</summary>
    public static BookmarkPlace Resolve( ReadingAnnotation annotation, string? source ) =>
        BookBookmarks.ResolveText( annotation.Offset, annotation.Length, annotation.Excerpt, source );

    /// <summary>The annotations of one resource in one book, in source order of their recorded ranges.</summary>
    public static IEnumerable<ReadingAnnotation> In( IEnumerable<ReadingAnnotation> annotations, BookSide side, string path, string? book ) =>
        annotations
            .Where( annotation => annotation.Side == side && annotation.Path == path && ( annotation.Book is null || book is null || annotation.Book == book ) )
            .OrderBy( annotation => annotation.Offset );

    /// <summary>
    /// The block ranges of a resource's annotations in a Design model built from its current source. An annotation whose text is
    /// gone has no span; one that crosses blocks has a span in each.
    /// </summary>
    public static IEnumerable<AnnotationSpan> Spans( DesignDocument model, BookSide side, string path, IEnumerable<ReadingAnnotation> annotations )
    {
        foreach ( var annotation in annotations )
        {
            var place = Resolve( annotation, model.Source );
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

    /// <summary>Whether an annotation's text, note, resource or color contains the filter; an empty filter matches all.</summary>
    public static bool Matches( ReadingAnnotation annotation, string? filter ) => string.IsNullOrWhiteSpace( filter ) ||
        new[]
        {
            annotation.Excerpt, annotation.Note ?? "", annotation.Path, annotation.Color
        }.Any( text => text.Contains( filter.Trim(), StringComparison.CurrentCultureIgnoreCase ) );

    /// <summary>The annotations with one of them replaced by <paramref name="change"/>; the list is unchanged when it is gone.</summary>
    public static ImmutableArray<ReadingAnnotation> Edit( ImmutableArray<ReadingAnnotation> annotations, string id, Func<ReadingAnnotation, ReadingAnnotation> change )
    {
        var index = annotations.Select( annotation => annotation.Id ).ToList().IndexOf( id );
        if ( index < 0 )
            return annotations;
        var edited = change( annotations[ index ] );
        return annotations.SetItem( index, edited with
        {
            Id = id,
            Note = Normalize( edited.Note ),
            Color = Colors.Contains( edited.Color ) ? edited.Color : annotations[ index ].Color
        } );
    }

    /// <summary>Points the annotations of a renamed resource at its new path.</summary>
    public static ImmutableArray<ReadingAnnotation> Rename( ImmutableArray<ReadingAnnotation> annotations, BookSide side, string from, string to ) =>
        [ .. annotations.Select( annotation => annotation.Side == side && annotation.Path == from ? annotation with
        {
            Path = to
        } : annotation ) ];

    internal static ImmutableArray<ReadingAnnotation> Restore( IEnumerable<ReadingAnnotation>? saved ) =>
        [ .. saved?
            .Where( annotation => !string.IsNullOrWhiteSpace( annotation.Id ) && Enum.IsDefined( annotation.Kind ) &&
                                  Enum.IsDefined( annotation.Side ) && Colors.Contains( annotation.Color ) && !string.IsNullOrWhiteSpace( annotation.Path ) &&
                                  annotation is { Offset: >= 0, Length: > 0 } && !string.IsNullOrEmpty( annotation.Excerpt ) )
            .DistinctBy( annotation => annotation.Id, StringComparer.Ordinal ) ?? [] ];

    private static string? Normalize( string? note ) => string.IsNullOrWhiteSpace( note ) ? null : note.Trim();
}
