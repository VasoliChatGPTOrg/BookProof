namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>A gap of the comparison in the Design flow: the block at it, the offset in the block's text and that text's length.</summary>
public sealed record FlowComparisonGap( Control Block, int TextOffset, int BlockTextLength, ComparisonGap Gap );

public sealed partial class DocumentFlowPanel
{
    private static readonly double[] GapDashes = [ 4, 3 ];

    /// <summary>
    /// The places where the other text has more (#737, "represent gaps"): a dashed line with a sign between two passages, or a wedge under the
    /// line between two words. Drawing them never changes the flow's layout.
    /// </summary>
    public List<FlowComparisonGap> ComparisonGaps { get; } = [];

    /// <summary>The brush of the gaps; nothing is drawn without it.</summary>
    [ StyledProperty ]
    public partial IBrush? GapInk { get; set; }

    /// <summary>The gap of the selected difference, which is drawn stronger.</summary>
    public FlowComparisonGap? SelectedGap { get; private set; }

    /// <summary>Marks the blocks of the selected difference, or its gap when this text lacks them.</summary>
    public void SelectChange( Control? first, Control? last, FlowComparisonGap? gap )
    {
        ( SelectedChangeBlock, SelectedChangeEnd, SelectedGap ) = ( first, last, gap );
        _backdrop.InvalidateVisual();
    }

    /// <summary>Draws the gaps of another comparison, in which the selected one is found again.</summary>
    public void ComparisonGapsChanged()
    {
        SelectedGap = SelectedGap is { } selected ? ComparisonGaps.FirstOrDefault( gap => gap.Gap.Change.Fingerprint == selected.Gap.Change.Fingerprint ) : null;
        _backdrop.InvalidateVisual();
    }

    /// <summary>The last block of the selected difference, which is the first one again when the difference is inside one.</summary>
    public Control? SelectedChangeEnd { get; private set; }

    private void DrawSelectedChange( DrawingContext context )
    {
        if ( ChangeAccent is null || BoundsInPaper( SelectedChangeBlock ) is not { } first )
            return;
        // A passage that continues in the next column or sheet is marked where it begins.
        var last = BoundsInPaper( SelectedChangeEnd ) is { } end && LayoutValue.Unchanged( end.X, first.X ) && end.Bottom > first.Bottom ? end : first;
        context.DrawRectangle( ChangeAccent, null, new Rect( first.X - 10, first.Y, 3, Math.Max( 12, last.Bottom - first.Y ) ), 1, 1 );
    }

    private void DrawComparisonGaps( DrawingContext context )
    {
        if ( GapInk is not { } ink )
            return;
        var normal = StudioLayout.Number( "ComparisonGap.Thickness", this );
        var selected = StudioLayout.Number( "ComparisonGap.SelectedThickness", this );
        foreach ( var gap in ComparisonGaps )
        {
            if ( GapPosition( gap ) is not { } position )
                continue;
            var thickness = ReferenceEquals( gap, SelectedGap ) ? selected : normal;
            if ( gap.Gap.Passages == 0 )
            {
                DrawWedge( context, new( ink, thickness ), position );
            }
            else
            {
                DrawGapLine( context, new( ink, thickness )
                {
                    DashStyle = new DashStyle( GapDashes, 0 )
                }, position );
                DrawGapSign( context, new( ink, normal ), position, gap.Gap.Side == BookSide.Original, EmptyRowsBefore( gap ) );
            }
        }
    }

    /// <summary>Where a gap is drawn; null while its block is not in the flow.</summary>
    public PrintedBreakPosition? GapPosition( FlowComparisonGap gap )
    {
        if ( gap.Block.TranslatePoint( default, this ) is not { } origin )
            return null;
        // Close to the passage it precedes, so a printed page break in the middle of the same space stays readable. Empty rows begin with it: beside a whole
        // inserted page they can fill the screen (#738).
        var rows = EmptyRowsBefore( gap );
        var position = gap.Gap switch
        {
            { Passages: 0 } => WordGap(),
            { Follows: true } => new PrintedBreakPosition( origin.Y + gap.Block.Bounds.Height + _paragraphGap / 4, null, 0 ),
            _ => new( origin.Y + Math.Min( - _paragraphGap / 4, _paragraphGap / 2 - rows ), null, 0 )
        };
        return FlowItemOf( gap.Block ) is { } item ? InColumn( item, position ) : position;

        PrintedBreakPosition WordGap()
        {
            var place = LinePosition( gap.Block, origin, gap.TextOffset, gap.BlockTextLength );
            var next = LinePosition( gap.Block, origin, gap.TextOffset + gap.Gap.Space, gap.BlockTextLength );
            // The line can break in the space; the gap then stands at the end of the first line.
            return LayoutValue.Unchanged( place.Top, next.Top ) ? place with
            {
                Column = ( place.Column + next.Column ) / 2
            } : place;
        }
    }

    /// <summary>The height of the empty rows that uniform typography puts before the passage after a gap.</summary>
    private double EmptyRowsBefore( FlowComparisonGap gap )
    {
        if ( gap.Gap is not { Passages: > 0, Follows: false } || FlowItemOf( gap.Block ) is not { } item )
            return 0;
        return ComparisonAlignment?.SpaceBefore( Children.IndexOf( item ) - DecoratorCount ) ?? 0;
    }

    /// <summary>A wedge under the line that points between the two words, as a proofreader marks an omission.</summary>
    private void DrawWedge( DrawingContext context, Pen pen, PrintedBreakPosition position )
    {
        if ( position.Column is not { } x )
            return;
        var size = StudioLayout.Number( "ComparisonGap.WedgeSize", this );
        var bottom = position.Top + position.LineHeight;
        Point top = new( x, bottom - size );
        context.DrawLine( pen, new( x - size / 2, bottom ), top );
        context.DrawLine( pen, top, new( x + size / 2, bottom ) );
    }

    private void DrawGapLine( DrawingContext context, Pen pen, PrintedBreakPosition position ) =>
        context.DrawLine( pen, new( position.Left ?? _columnLeft, position.Top ), new( position.Right ?? _columnRight, position.Top ) );

    /// <summary>
    /// Says whether the other text adds passages here or has those that this one lost. The sign stands in the margin, where a dash of the line
    /// cannot be taken for a minus. A line goes down from it along the empty rows.
    /// </summary>
    private void DrawGapSign( DrawingContext context, Pen pen, PrintedBreakPosition position, bool added, double rows )
    {
        var radius = StudioLayout.Number( "ComparisonGap.SignSize", this ) / 2;
        var arm = radius / 2;
        Point center = new( ( position.Left ?? _columnLeft ) - radius - StudioLayout.Number( "ComparisonGap.SignGap", this ), position.Top );
        context.DrawEllipse( null, pen, center, radius, radius );
        context.DrawLine( pen, center - new Point( arm, 0 ), center + new Point( arm, 0 ) );
        if ( added )
        {
            context.DrawLine( pen, center - new Point( 0, arm ), center + new Point( 0, arm ) );
        }

        var end = position.Top + rows - _paragraphGap;
        if ( end > center.Y + 2 * radius )
        {
            context.DrawLine( new Pen( pen.Brush, pen.Thickness )
            {
                DashStyle = new DashStyle( GapDashes, 0 )
            }, center + new Point( 0, radius ), center.WithY( end ) );
        }
    }
}
