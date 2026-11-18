using System.Globalization;
using Avalonia.Automation;

namespace BookProof.App.Documents;

/// <summary>An optional view ruler aligned to the rendered text area; it never edits book markup.</summary>
internal sealed class DocumentRuler( DocumentFlowPanel flow ) : Control
{
    private const int TickSpacing = 10;
    private const int MajorTickSpacing = 100;
    private const int MediumTickSpacing = 50;
    private const string PixelUnit = "px";

    public static readonly StyledProperty<IBrush?> InkProperty = AvaloniaProperty.Register<DocumentRuler, IBrush?>( nameof( Ink ) );
    public static readonly StyledProperty<IBrush?> EdgeProperty = AvaloniaProperty.Register<DocumentRuler, IBrush?>( nameof( Edge ) );
    public static readonly StyledProperty<IBrush?> SurfaceProperty = AvaloniaProperty.Register<DocumentRuler, IBrush?>( nameof( Surface ) );

    public IBrush? Ink
    {
        get => GetValue( InkProperty );
        set => SetValue( InkProperty, value );
    }

    public IBrush? Edge
    {
        get => GetValue( EdgeProperty );
        set => SetValue( EdgeProperty, value );
    }

    public IBrush? Surface
    {
        get => GetValue( SurfaceProperty );
        set => SetValue( SurfaceProperty, value );
    }

    protected override void OnAttachedToVisualTree( VisualTreeAttachmentEventArgs e )
    {
        base.OnAttachedToVisualTree( e );
        flow.LayoutUpdated += Update;
        AutomationProperties.SetName( this, UiText.DocumentRulerName );
    }

    protected override void OnDetachedFromVisualTree( VisualTreeAttachmentEventArgs e )
    {
        flow.LayoutUpdated -= Update;
        base.OnDetachedFromVisualTree( e );
    }

    private void Update( object? sender, EventArgs args ) => InvalidateVisual();

    protected override void OnPropertyChanged( AvaloniaPropertyChangedEventArgs change )
    {
        base.OnPropertyChanged( change );
        if ( change.Property == InkProperty || change.Property == EdgeProperty || change.Property == SurfaceProperty )
        {
            InvalidateVisual();
        }
    }

    public override void Render( DrawingContext context )
    {
        context.DrawRectangle( Surface, null, new Rect( Bounds.Size ) );
        var text = flow.FirstTextBounds;
        var edge = Edge;
        var ink = Ink;
        if ( text.Width <= 0 || edge is null || ink is null )
            return;

        var left = flow.TranslatePoint( new Point( text.X, 0 ), this )?.X ?? text.X;
        var thickness = StudioLayout.Number( "Ruler.BorderThickness", this );
        var fontSize = StudioLayout.Number( "Ruler.LabelSize", this );
        var labelInset = StudioLayout.Number( "Ruler.LabelInset", this );
        var pen = new Pen( edge, thickness );
        var bottom = Bounds.Height - thickness;
        context.DrawLine( pen, new Point( 0, bottom ), new Point( Bounds.Width, bottom ) );
        var unit = Label( PixelUnit, ink, fontSize );
        var unitX = Math.Max( 0, Bounds.Width - unit.Width - labelInset );
        context.DrawText( unit, new Point( unitX, thickness ) );
        DrawTicks( context, text.Width, left, bottom, pen, ink, fontSize, unitX, labelInset );
    }

    private void DrawTicks( DrawingContext context, double width, double left, double bottom, Pen pen, IBrush ink,
        double fontSize, double unitX, double labelInset )
    {
        var major = StudioLayout.Number( "Ruler.MajorTickLength", this );
        var medium = StudioLayout.Number( "Ruler.MediumTickLength", this );
        var minor = StudioLayout.Number( "Ruler.MinorTickLength", this );
        for ( var position = 0; position <= width; position += TickSpacing )
        {
            var x = left + position;
            var isMajor = position % MajorTickSpacing == 0;
            var length = isMajor ? major : position % MediumTickSpacing == 0 ? medium : minor;
            context.DrawLine( pen, new Point( x, bottom - length ), new Point( x, bottom ) );
            if ( !isMajor )
                continue;

            var label = Label( position.ToString( CultureInfo.InvariantCulture ), ink, fontSize );
            if ( x + label.Width + labelInset * 2 <= unitX )
            {
                context.DrawText( label, new Point( x + labelInset, pen.Thickness ) );
            }
        }
    }

    private static FormattedText Label( string value, IBrush ink, double fontSize ) =>
        new( value, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, fontSize, ink );
}
