using System.Globalization;
using Avalonia.Automation;

namespace BookProof.App.Documents;

/// <summary>An optional view ruler aligned to the rendered text area; it never edits book markup.</summary>
internal sealed class DocumentRuler( DocumentFlowPanel flow ) : Control
{
    private const int TickSpacing = 10;
    private const int MajorTickSpacing = 100;
    private const int MediumTickSpacing = 50;
    private const int MajorTickLength = 8;
    private const int MediumTickLength = 6;
    private const int MinorTickLength = 3;
    private const int NumberLabelWidth = 28;
    private const int UnitLabelReservedWidth = 20;
    private const int NumberLabelOffset = 3;
    private const int LabelTop = 1;
    private const int UnitLabelRightOffset = 18;
    private const int BorderThickness = 1;
    private const int LabelFontSize = 9;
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
        var pen = new Pen( edge, BorderThickness );
        var bottom = Bounds.Height - BorderThickness;
        context.DrawLine( pen, new Point( 0, bottom ), new Point( Bounds.Width, bottom ) );
        DrawTicks( context, text.Width, left, bottom, pen, ink );
        DrawLabel( context, PixelUnit, new Point( Math.Max( 0, Bounds.Width - UnitLabelRightOffset ), LabelTop ), ink );
    }

    private static int TickLength( int position ) => position switch
    {
        _ when position % MajorTickSpacing == 0 => MajorTickLength,
        _ when position % MediumTickSpacing == 0 => MediumTickLength,
        _ => MinorTickLength
    };

    private void DrawTicks( DrawingContext context, double width, double left, double bottom, Pen pen, IBrush ink )
    {
        for ( var position = 0; position <= width; position += TickSpacing )
        {
            var x = left + position;
            context.DrawLine( pen, new Point( x, bottom - TickLength( position ) ), new Point( x, bottom ) );
            if ( position % MajorTickSpacing == 0 && x + NumberLabelWidth < Bounds.Width - UnitLabelReservedWidth )
            {
                DrawLabel( context, position.ToString( CultureInfo.InvariantCulture ), new Point( x + NumberLabelOffset, LabelTop ), ink );
            }
        }
    }

    private static void DrawLabel( DrawingContext context, string value, Point position, IBrush ink ) => context.DrawText(
        new FormattedText( value, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, LabelFontSize, ink ), position );
}
