using System.Globalization;

namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>One annotation note shown beside the flow item that holds its text.</summary>
public sealed record MarginNote( Control Block, string Text, IBrush Brush );

public sealed partial class DocumentFlowPanel
{
    /// <summary>Space between a note and the paper and between stacked notes.</summary>
    private const double NoteGap = 6;

    /// <summary>Width of the colored bar that leads each note.</summary>
    private const double NoteBar = 3;

    /// <summary>The reader's notes and the margins that show them; the paper keeps its width, the flow widens to make room.</summary>
    private List<MarginNote> MarginNotes { get; } = [];

    public ( AnnotationMargin Side, double Width ) NoteMargin
    {
        get;
        private set
        {
            field = value;
            InvalidateMeasure();
        }
    } = ( AnnotationMargin.None, 0 );

    /// <summary>Places each note of a rendered document beside the first block of its text and sizes the note margins.</summary>
    public void AddNotes( RenderedDesignDocument document, IEnumerable<AnnotationSpan> spans, AnnotationDisplay display, Func<string, IBrush> brush )
    {
        foreach ( var span in spans.Where( span => !string.IsNullOrWhiteSpace( span.Annotation.Note ) ).DistinctBy( span => span.Annotation.Id ) )
        {
            if ( document.Blocks.GetValueOrDefault( span.BlockIndex ) is { } block )
            {
                MarginNotes.Add( new( block, span.Annotation.Note!, brush( span.Annotation.Color ) ) );
            }
        }

        NoteMargin = ( display.Shown ? display.Margin : AnnotationMargin.None, display.MarginWidth );
    }

    public int NotesDrawn { get; private set; }

    private double LeftNoteMargin => MarginNotes.Count > 0 && NoteMargin.Side is AnnotationMargin.Left or AnnotationMargin.Both ? NoteMargin.Width : 0;

    private double RightNoteMargin => MarginNotes.Count > 0 && NoteMargin.Side is AnnotationMargin.Right or AnnotationMargin.Both ? NoteMargin.Width : 0;

    /// <summary>
    /// Draws each note beside its block, below the previous note on the same side so notes never overlap. With margins on both sides
    /// notes alternate between them.
    /// </summary>
    private void DrawMarginNotes( DrawingContext context, double paperLeft, double paperRight )
    {
        NotesDrawn = 0;
        if ( NoteMargin.Side == AnnotationMargin.None || Ink is not { } ink )
            return;
        var fontSize = StudioLayout.Number( "Paper.NumberSize", this );
        var bottoms = new Dictionary<bool, double>();
        var index = 0;
        foreach ( var note in MarginNotes )
        {
            if ( BoundsInPaper( note.Block ) is not { } block )
                continue;
            var left = NoteMargin.Side == AnnotationMargin.Left || NoteMargin.Side == AnnotationMargin.Both && index % 2 == 1;
            index ++;
            var width = NoteMargin.Width - 2 * NoteGap - NoteBar;
            var text = new FormattedText( note.Text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, fontSize, ink )
            {
                MaxTextWidth = Math.Max( 1, width )
            };
            var top = Math.Max( block.Y, bottoms.GetValueOrDefault( left, double.NegativeInfinity ) + NoteGap );
            var x = left ? paperLeft - NoteMargin.Width + NoteGap : paperRight + NoteGap;
            context.FillRectangle( note.Brush, new Rect( x, top, NoteBar, text.Height ) );
            context.DrawText( text, new Point( x + NoteBar + NoteGap, top ) );
            bottoms[ left ] = top + text.Height;
            NotesDrawn ++;
        }
    }
}
