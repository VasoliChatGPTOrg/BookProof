using System.Globalization;
using Avalonia.VisualTree;

namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>A source mark shown in the Design flow: the block that holds its place, the offset in the block's text, that text's length and the mark.</summary>
public sealed record FlowSourceMark( Control Block, int TextOffset, int BlockTextLength, SourceMark Mark );

public sealed partial class DocumentFlowPanel
{
    /// <summary>Dash pattern of the tick of an uncertain mark, in pen widths.</summary>
    private static readonly double[] UncertainMarkDashes = [ 2, 2 ];

    /// <summary>The smallest size a label is set in to fit its strip, as a share of its normal size; a longer label is cut short.</summary>
    private const double SmallestMarkLabel = .7;

    /// <summary>The marks a host has for one rendered document of the flow, placed at its blocks as they were last read.</summary>
    private sealed class SourceMarkSource( RenderedDesignDocument document, Func<IReadOnlyList<SourceMark>> marks )
    {
        private IReadOnlyList<SourceMark> _read = [];

        public ImmutableArray<FlowSourceMark> Placed { get; private set; } = [];

        /// <summary>
        /// Reads the host's present marks; false when they are the ones already placed. The host's offsets are offsets in the
        /// committed text, so a document rendered from another text (a draft's preview, or text since edited in place) shows no
        /// marks until it is rendered again. A mark between blocks stands before the block that follows it; one after every block
        /// is not shown.
        /// </summary>
        public bool Read()
        {
            var present = document.Model.ReadFrom( document.Buffer.Baseline ) ? marks() : [];
            if ( present.SequenceEqual( _read ) )
                return false;

            _read = present;
            Placed = [ .. present.Select( Place ).OfType<FlowSourceMark>() ];
            return true;
        }

        private FlowSourceMark? Place( SourceMark mark )
        {
            var location = document.Model.LocationAtSource( document.Buffer.Side, document.Buffer.Path, mark.Offset );
            var ( index, offset ) = location.BlockIndex is { } holding ? ( holding, location.TextOffset ) : ( document.Model.BlockStartingFrom( mark.Offset ) ?? - 1, 0 );
            return document.Blocks.GetValueOrDefault( index ) is { } block ? new( block, offset, document.Model.Blocks[ index ].TextContent.Length, mark ) : null;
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

    /// <summary>Where the last render drew the rows of each entry of <see cref="SourceMarkLabelsDrawn"/>, in the flow's coordinates.</summary>
    public IReadOnlyList<Rect> SourceMarkLabelBounds { get; private set; } = [];

    /// <summary>The labels the last render cut short, because the strip beside their text does not hold them even in the smallest size.</summary>
    public int SourceMarkLabelsCut { get; private set; }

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
        // Every source is read, also after the first one that changed.
        if ( _sourceMarkSources.ConvertAll( source => source.Read() ).Contains( true ) )
        {
            _backdrop.InvalidateVisual();
        }
    }

    private void DrawSourceMarks( DrawingContext context )
    {
        SourceMarkTicksDrawn = 0;
        SourceMarkLabelsCut = 0;
        SourceMarkLabelsDrawn = [];
        SourceMarkLabelBounds = [];
        if ( SourceMarkInk is not { } ink )
            return;

        var labelGap = StudioLayout.Number( "PageBreak.LabelGap", this );
        var labelSize = StudioLayout.Number( "PageBreak.LabelSize", this );
        var thickness = StudioLayout.Number( "PageBreak.Thickness", this );
        var columnGap = StudioLayout.Number( "Paper.ColumnGap", this );
        var paperLeft = _papers.Count > 0 ? _papers[ 0 ].Left : 0;
        List<string> drawn = [];
        List<Rect> bounds = [];
        foreach ( var line in SourceMarks
            .Select( mark => ( mark.Mark, Position: MarkPosition( mark ) ) )
            .Where( placed => placed.Position is not null )
            .Select( placed => ( placed.Mark, Position: placed.Position!.Value ) )
            .GroupBy( placed => ( Top: Math.Round( placed.Position.Top ), placed.Position.Left ) ) )
        {
            var ( _, first ) = line.First();
            foreach ( var ( mark, position ) in line )
            {
                if ( position.Column is not { } tick )
                    continue;
                context.DrawLine( MarkPen( ink, thickness, mark.Uncertain ), new( tick, position.Top ), new( tick, position.Top + position.LineHeight ) );
                SourceMarkTicksDrawn ++;
            }

            // The labels stand in the free strip left of their column: the paper's margin, or the gap after the column before it.
            // Parallel labels the strip cannot hold side by side stand one above the other, as a printed edition stacks them. A label
            // longer than the strip is set smaller, so that it is still read whole beside a narrow page, and ends in an ellipsis below
            // the smallest size rather than running into text or off the paper.
            string[] texts = [ .. line.Select( placed => placed.Mark.Text ) ];
            var text = string.Join( SourceMark.Separator, texts );
            var column = first.Left ?? _columnLeft;
            var edge = column - labelGap;
            var strip = column > _columnLeft ? column - columnGap + labelGap : paperLeft;
            var room = Math.Max( labelSize, edge - strip );
            if ( Label( text, labelSize ).Width <= room )
            {
                texts = [ text ];
            }

            FormattedText[] rows = [ .. texts.Select( row => Fitted( row, room ) ) ];
            var top = rows.Length == 1 ? first.Top + ( first.LineHeight - rows[ 0 ].Height ) / 2 : first.Top;
            foreach ( var row in rows )
            {
                Rect place = new( Math.Max( strip, edge - row.Width ), top, row.Width, row.Height );
                context.DrawText( row, place.TopLeft );
                bounds.Add( place );
                top += row.Height;
            }

            drawn.Add( text );
        }

        SourceMarkLabelsDrawn = drawn;
        SourceMarkLabelBounds = bounds;
        return;

        FormattedText Label( string text, double size ) => new( text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, size, ink );

        FormattedText Fitted( string text, double width )
        {
            var label = Label( text, labelSize );
            var share = width / label.Width;
            if ( share >= 1 )
                return label;

            label = Label( text, labelSize * Math.Max( SmallestMarkLabel, share ) );
            if ( share >= SmallestMarkLabel )
                return label;

            SourceMarkLabelsCut ++;
            label.MaxTextWidth = width;
            label.MaxLineCount = 1;
            label.Trimming = TextTrimming.CharacterEllipsis;
            return label;
        }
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
