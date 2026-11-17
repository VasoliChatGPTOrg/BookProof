using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;

namespace BookProof.App;

/// <summary>An optional view ruler aligned to the rendered text area; it never edits book markup.</summary>
internal sealed class DocumentRuler( DocumentFlowPanel flow ):Control
{
    public static readonly StyledProperty<IBrush?> InkProperty = AvaloniaProperty.Register<DocumentRuler, IBrush?>( nameof( Ink ) );
    public static readonly StyledProperty<IBrush?> EdgeProperty = AvaloniaProperty.Register<DocumentRuler, IBrush?>( nameof( Edge ) );
    public static readonly StyledProperty<IBrush?> SurfaceProperty = AvaloniaProperty.Register<DocumentRuler, IBrush?>( nameof( Surface ) );
    public IBrush? Ink
    {
        get => GetValue( InkProperty ); set => SetValue( InkProperty, value );
    }
    public IBrush? Edge
    {
        get => GetValue( EdgeProperty ); set => SetValue( EdgeProperty, value );
    }
    public IBrush? Surface
    {
        get => GetValue( SurfaceProperty ); set => SetValue( SurfaceProperty, value );
    }

    protected override void OnAttachedToVisualTree( VisualTreeAttachmentEventArgs e )
    {
        base.OnAttachedToVisualTree( e );
        flow.LayoutUpdated += Update;
        AutomationProperties.SetName( this, "Document view ruler in CSS pixels" );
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
        if ( text.Width <= 0 || Edge == null || Ink == null )
            return;
        var left = flow.TranslatePoint( new Point( text.X, 0 ), this )?.X ?? text.X;
        var pen = new Pen( Edge, 1 );
        var bottom = Bounds.Height - 1;
        context.DrawLine( pen, new Point( 0, bottom ), new Point( Bounds.Width, bottom ) );
        for ( var value = 0; value <= text.Width; value += 10 )
        {
            var x = left + value;
            var major = value % 100 == 0;
            context.DrawLine( pen, new Point( x, bottom - ( major ? 8:value % 50 == 0 ? 6:3 ) ), new Point( x, bottom ) );
            if ( major && x + 28 < Bounds.Width - 20 )
            {
                Label( value.ToString( CultureInfo.InvariantCulture ), new Point( x + 3, 1 ) );
            }
        }
        Label( "px", new Point( Math.Max( 0, Bounds.Width - 18 ), 1 ) );
        void Label( string value, Point position ) => context.DrawText( new FormattedText( value, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, 9, Ink ), position );
    }
}
