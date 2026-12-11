using AvaloniaEdit.Rendering;
using TextEditor = AvaloniaEdit.TextEditor;
using TextSegment = AvaloniaEdit.Document.TextSegment;

namespace Vipl.BookProof.App.Editing;

/// <summary>Draws the reader's annotations on a Code editor's text where their excerpts are now; it never changes the text.</summary>
internal sealed class SourceAnnotationMarkers( TextEditor editor, Func<IEnumerable<( ReadingAnnotation Annotation, IBrush Brush )>> annotations ) : IBackgroundRenderer
{
    internal const KnownLayer DrawLayer = KnownLayer.Background;

    /// <summary>Opacity of a highlight, so the text stays readable over its color.</summary>
    private const double HighlightOpacity = .35;

    internal int Drawn { get; private set; }

    public KnownLayer Layer => DrawLayer;

    public void Draw( TextView textView, DrawingContext context )
    {
        Drawn = 0;
        var text = editor.Text;
        foreach ( var ( annotation, brush ) in annotations() )
        {
            var place = ReadingAnnotations.Resolve( annotation, text );
            if ( place.State == BookmarkState.Missing || place.Offset + place.Length > text.Length )
                continue;
            var segment = new TextSegment
            {
                StartOffset = place.Offset,
                Length = place.Length
            };
            foreach ( var rectangle in BackgroundGeometryBuilder.GetRectsForSegment( textView, segment ) )
            {
                if ( annotation.Kind == AnnotationKind.Underline )
                {
                    context.DrawLine( new Pen( brush, 2 ), rectangle.BottomLeft, rectangle.BottomRight );
                }
                else
                {
                    using ( context.PushOpacity( HighlightOpacity ) )
                    {
                        context.FillRectangle( brush, rectangle );
                    }
                }

                Drawn ++;
            }
        }
    }
}
