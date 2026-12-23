namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>
/// The look of one ink stroke, whose points are fractions of a frame on the page. A marker is translucent, so the text under it stays readable, and a
/// pencil is thinner where the pressure was lighter.
/// </summary>
public readonly record struct InkMark( IReadOnlyList<InkPoint> Points, InkTool Tool, IBrush Brush, double Width )
{
    /// <summary>Opacity of a marker over the text.</summary>
    private const double MarkerOpacity = .28;

    /// <summary>The share of its width a pencil keeps at no pressure.</summary>
    private const double LightestPencil = .35;

    public static InkMark Of( InkTool tool, InkBrush brush, IReadOnlyList<InkPoint> points, double scale ) =>
        new( points, tool, new SolidColorBrush( Color.Parse( brush.Color ), tool == InkTool.Marker ? MarkerOpacity : 1 ), brush.Width * scale );

    public void Draw( DrawingContext context, Rect frame )
    {
        if ( Points.Count == 1 )
        {
            var radius = Thickness( Points[ 0 ] ) / 2;
            context.DrawEllipse( Brush, null, Points[ 0 ].In( frame ), radius, radius );
            return;
        }

        if ( Tool != InkTool.Pencil )
        {
            context.DrawGeometry( null, Pen( Width ), Curve( frame ) );
            return;
        }

        for ( var index = 1; index < Points.Count; index ++ )
        {
            context.DrawLine( Pen( Thickness( Points[ index ] ) ), Points[ index - 1 ].In( frame ), Points[ index ].In( frame ) );
        }
    }

    /// <summary>One line through the points, rounded between them. A single line does not cover itself where it is translucent.</summary>
    private StreamGeometry Curve( Rect frame )
    {
        StreamGeometry curve = new();
        using var line = curve.Open();
        line.BeginFigure( Points[ 0 ].In( frame ), false );
        for ( var index = 1; index < Points.Count - 1; index ++ )
        {
            var ( point, next ) = ( Points[ index ].In( frame ), Points[ index + 1 ].In( frame ) );
            line.QuadraticBezierTo( point, ( point + next ) / 2 );
        }

        line.LineTo( Points[ ^ 1 ].In( frame ) );
        line.EndFigure( false );
        return curve;
    }

    private Pen Pen( double thickness ) => new( Brush, thickness, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round );

    private double Thickness( InkPoint point ) => Tool == InkTool.Pencil ? Width * ( LightestPencil + ( 1 - LightestPencil ) * point.Pressure ) : Width;
}
