using System.Globalization;
using Avalonia.VisualTree;

namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>A source mark shown in the Design flow: the block that holds its place, the offset in the block's text, that text's length and the mark.</summary>
public sealed record FlowSourceMark( Control Block, int TextOffset, int BlockTextLength, SourceMark Mark );

public sealed partial class DocumentFlowPanel
{
    /// <summary>Dash pattern of the tick of an uncertain mark, in pen widths.</summary>
    private static readonly double[] UncertainMarkDashes = [ 2, 2 ];

    /// <summary>The marks a host has for one rendered document of the flow, placed at its blocks as they were last read.</summary>
    private sealed class SourceMarkSource( RenderedDesignDocument document, Func<IReadOnlyList<SourceMark>> marks )
    {
        private IReadOnlyList<SourceMark> _read = [];

        public ImmutableArray<FlowSourceMark> Placed { get; private set; } = [];

        /// <summary>Reads the host's present marks; false when they are the ones already placed. A mark outside every block is not shown.</summary>
        public bool Read()
        {
            var present = marks();
            if ( present.SequenceEqual( _read ) )
                return false;

            _read = present;
            Placed = [ .. present.Select( Place ).OfType<FlowSourceMark>() ];
            return true;
        }

        private FlowSourceMark? Place( SourceMark mark )
        {
            var location = document.Model.LocationAtSource( document.Buffer.Side, document.Buffer.Path, mark.Offset );
            return location.BlockIndex is { } index && document.Blocks.GetValueOrDefault( index ) is { } block
                ? new( block, location.TextOffset, document.Model.Blocks[ index ].TextContent.Length, mark )
                : null;
        }
    }

    private readonly List<SourceMarkSource> _sourceMarkSources = [];

    /// <summary>
    /// The labels modules place in the shown documents' text (#686 "inline Design/Code markers"): a tick at each place and the labels of
    /// a line in the left margin, like the marginal numbers of a scholarly edition. Drawing them never changes the flow's layout.
    /// </summary>
    public IEnumerable<FlowSourceMark> SourceMarks => _sourceMarkSources.SelectMany( source => source.Placed );

    /// <summary>The brush of the ticks and their labels; nothing is drawn without it.</summary>
    public IBrush? SourceMarkInk { get; private set; }

    /// <summary>The label texts drawn by the last render, one entry per text line that carries labels, for the visual checks.</summary>
    public IReadOnlyList<string> SourceMarkLabelsDrawn { get; private set; } = [];

    /// <summary>The ticks drawn by the last render.</summary>
    public int SourceMarkTicksDrawn { get; private set; }

    /// <summary>Shows the marks a host has for a rendered document of this flow, each at its block and text offset.</summary>
    public void ShowSourceMarks( RenderedDesignDocument document, Func<IReadOnlyList<SourceMark>> marks, IBrush? ink )
    {
        SourceMarkInk = ink;
        SourceMarkSource source = new( document, marks );
        source.Read();
        _sourceMarkSources.Add( source );
    }

    /// <summary>Reads the hosts' present marks again, after what they describe changed, and draws again when they differ.</summary>
    public void RefreshSourceMarks()
    {
        var changed = false;
        foreach ( var source in _sourceMarkSources )
        {
            changed |= source.Read();
        }
        if ( changed )
        {
            _backdrop.InvalidateVisual();
        }
    }

    private void DrawSourceMarks( DrawingContext context )
    {
        SourceMarkTicksDrawn = 0;
        SourceMarkLabelsDrawn = [];
        if ( SourceMarkInk is not { } ink )
            return;

        var labelGap = StudioLayout.Number( "PageBreak.LabelGap", this );
        var labelSize = StudioLayout.Number( "PageBreak.LabelSize", this );
        var thickness = StudioLayout.Number( "PageBreak.Thickness", this );
        List<string> drawn = [];
        foreach ( var line in SourceMarks
            .Select( mark => ( mark.Mark, Position: MarkPosition( mark ) ) )
            .Where( placed => placed.Position is not null )
            .Select( placed => ( placed.Mark, Position: placed.Position!.Value ) )
            .GroupBy( placed => ( Top: Math.Round( placed.Position.Top ), placed.Position.Left ) ) )
        {
            var ( _, first ) = line.First();
            foreach ( var ( mark, position ) in line )
            {
                if ( position.Column is not { } column )
                    continue;
                context.DrawLine( MarkPen( ink, thickness, mark.Uncertain ), new( column, position.Top ), new( column, position.Top + position.LineHeight ) );
                SourceMarkTicksDrawn ++;
            }

            // Parallel labels the margin cannot hold side by side stand one above the other, as a printed edition stacks them.
            string[] texts = [ .. line.Select( placed => placed.Mark.Text ) ];
            var text = string.Join( SourceMark.Separator, texts );
            var edge = ( first.Left ?? _columnLeft ) - labelGap;
            var joined = Label( text );
            FormattedText[] rows = joined.Width <= edge || texts.Length == 1 ? [ joined ] : [ .. texts.Select( Label ) ];
            var top = rows.Length == 1 ? first.Top + ( first.LineHeight - joined.Height ) / 2 : first.Top;
            foreach ( var row in rows )
            {
                context.DrawText( row, new( Math.Max( 0, edge - row.Width ), top ) );
                top += row.Height;
            }

            drawn.Add( text );
        }

        SourceMarkLabelsDrawn = drawn;
        return;

        FormattedText Label( string text ) => new( text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, labelSize, ink );
    }

    /// <summary>The rendered line that holds a mark, within its reading column; null while its block is not in the flow.</summary>
    private PrintedBreakPosition? MarkPosition( FlowSourceMark mark )
    {
        if ( mark.Block.TranslatePoint( default, this ) is not { } origin )
            return null;

        var position = LinePosition( mark.Block, origin, mark.TextOffset, mark.BlockTextLength );
        return FlowItemOf( mark.Block ) is { } item ? InColumn( item, position ) : position;
    }

    /// <summary>The top-level flow item that holds a block.</summary>
    private Control? FlowItemOf( Control block ) => block.GetSelfAndVisualAncestors()
        .OfType<Control>()
        .FirstOrDefault( control => ReferenceEquals( control.GetVisualParent(), this ) );

    private static Pen MarkPen( IBrush ink, double thickness, bool uncertain ) => new( ink, thickness )
    {
        DashStyle = uncertain ? new DashStyle( UncertainMarkDashes, 0 ) : null
    };
}
