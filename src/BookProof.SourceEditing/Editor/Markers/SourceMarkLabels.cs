using System.Globalization;
using AvaloniaEdit.Rendering;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.SourceEditing;

/// <summary>
/// Draws the labels a module places in a Code editor's text (#686 "inline Design/Code markers"): a tick at each place and the labels
/// of a line after its end, or at the right edge of the view on the editor's background when the line runs past it, so the labels of
/// a long line stay in sight. Labels that would cover more than a share of the view are cut short, so they never hide their line.
/// It never changes the text, the caret, the selection or the line layout, and draws nothing when it is given no marks.
/// </summary>
public sealed class SourceMarkLabels : Control
{
    private readonly TextEditor _editor;
    private readonly Func<IReadOnlyList<SourceMark>> _marks;
    private readonly Func<IBrush> _ink;

    /// <summary>Stands above the editor's text and caret, so a label kept in sight on a long line is not written over by the line.</summary>
    public SourceMarkLabels( TextEditor editor, Func<IReadOnlyList<SourceMark>> marks, Func<IBrush> ink )
    {
        ( _editor, _marks, _ink ) = ( editor, marks, ink );
        IsHitTestVisible = false;
        var view = editor.TextArea.TextView;
        view.InsertLayer( this, KnownLayer.Caret, LayerInsertionPosition.Above );
        view.VisualLinesChanged += Redraw;
        view.ScrollOffsetChanged += Redraw;
    }

    /// <summary>Takes the labels out of the editor they were drawn in.</summary>
    public void Detach()
    {
        var view = _editor.TextArea.TextView;
        view.VisualLinesChanged -= Redraw;
        view.ScrollOffsetChanged -= Redraw;
        view.Layers.Remove( this );
    }

    private void Redraw( object? sender, EventArgs e ) => InvalidateVisual();

    /// <summary>The theme brush the labels and ticks are drawn with.</summary>
    public const string InkResource = "Studio.Accent";

    /// <summary>Size of a label relative to the editor's text.</summary>
    private const double LabelScale = .8;

    /// <summary>Space between the end of a line and its labels, in device-independent pixels.</summary>
    private const double LabelGap = 16;

    /// <summary>Space around a label that stands on the editor's background over the end of a long line.</summary>
    private const double LabelPadding = 4;

    /// <summary>The share of the view's width the labels of one line may take; longer labels end in an ellipsis.</summary>
    private const double LabelShare = .4;

    private const double TickWidth = 1.5;

    /// <summary>Dash pattern of the tick of an uncertain label, in pen widths.</summary>
    private static readonly double[] UncertainDashes = [ 2, 2 ];

    /// <summary>The label texts drawn by the last render, one entry per line that carries labels, for the visual checks.</summary>
    public IReadOnlyList<string> Drawn { get; private set; } = [];

    /// <summary>Where the last render drew each entry of <see cref="Drawn"/>, in the view's coordinates.</summary>
    public IReadOnlyList<Rect> DrawnBounds { get; private set; } = [];

    /// <summary>The ticks drawn by the last render.</summary>
    public int TicksDrawn { get; private set; }

    public override void Render( DrawingContext context )
    {
        var textView = _editor.TextArea.TextView;
        TicksDrawn = 0;
        Drawn = [];
        DrawnBounds = [];
        var shown = _marks();
        if ( shown.Count == 0 || !textView.VisualLinesValid )
            return;

        var brush = _ink();
        List<string> drawn = [];
        List<Rect> bounds = [];
        foreach ( var line in textView.VisualLines )
        {
            var start = line.FirstDocumentLine.Offset;
            var end = line.LastDocumentLine.EndOffset;
            foreach ( var group in shown
                .Where( mark => mark.Offset >= start && mark.Offset <= end )
                .GroupBy( mark => line.GetTextLine( line.GetVisualColumn( mark.Offset - start ) ) ) )
            {
                var top = line.GetTextLineVisualYPosition( group.Key, VisualYPosition.LineTop ) - textView.ScrollOffset.Y;
                var bottom = line.GetTextLineVisualYPosition( group.Key, VisualYPosition.LineBottom ) - textView.ScrollOffset.Y;
                foreach ( var mark in group )
                {
                    var x = line.GetTextLineVisualXPosition( group.Key, line.GetVisualColumn( mark.Offset - start ) ) - textView.ScrollOffset.X;
                    context.DrawLine( TickPen( brush, mark.Uncertain ), new( x, top ), new( x, bottom ) );
                    TicksDrawn ++;
                }

                var text = string.Join( SourceMark.Separator, group.Select( mark => mark.Text ) );
                FormattedText label = new( text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new( _editor.FontFamily ), _editor.FontSize * LabelScale, brush )
                {
                    MaxTextWidth = Math.Max( LabelGap, textView.Bounds.Width * LabelShare ),
                    MaxLineCount = 1,
                    Trimming = TextTrimming.CharacterEllipsis
                };

                // The line's text ends at its right extent, which is not its last character where that one is written right to left.
                var lastColumn = line.GetTextLineVisualXPosition( group.Key, line.GetTextLineVisualStartColumn( group.Key ) + group.Key.Length );
                var lineEnd = Math.Max( lastColumn, group.Key.Start + group.Key.WidthIncludingTrailingWhitespace ) - textView.ScrollOffset.X;
                var left = Math.Max( LabelPadding, Math.Min( lineEnd + LabelGap, textView.Bounds.Width - label.Width - LabelPadding ) );
                Rect place = new( left, top + ( bottom - top - label.Height ) / 2, label.Width, label.Height );
                if ( left < lineEnd + LabelGap && _editor.Background is { } background )
                {
                    context.FillRectangle( background, new( left - LabelPadding, top, label.Width + 2 * LabelPadding, bottom - top ) );
                }

                context.DrawText( label, place.TopLeft );
                bounds.Add( place );
                drawn.Add( text );
            }
        }

        Drawn = drawn;
        DrawnBounds = bounds;
    }

    private static Pen TickPen( IBrush brush, bool uncertain ) => new( brush, TickWidth )
    {
        DashStyle = uncertain ? new DashStyle( UncertainDashes, 0 ) : null
    };
}
