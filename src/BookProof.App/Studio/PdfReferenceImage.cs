using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using BookProof.Core;

namespace BookProof.App;

internal sealed class PdfReferenceImage:Image
{
    public static readonly StyledProperty<IBrush?> RegionBrushProperty = AvaloniaProperty.Register<PdfReferenceImage, IBrush?>( nameof( RegionBrush ) );
    public IBrush? RegionBrush
    {
        get => GetValue( RegionBrushProperty ); set => SetValue( RegionBrushProperty, value );
    }
    private readonly RegionOverlay _overlay;
    private PdfReferenceRegion? _region;
    internal PdfReferenceRegion? Region
    {
        get => _region; set
        {
            _region = value;
            _overlay.InvalidateVisual();
        }
    }
    internal Rect RegionBounds => _region is { } r ? new( r.X * Bounds.Width, r.Y * Bounds.Height, r.Width * Bounds.Width, r.Height * Bounds.Height ):default;
    internal PdfReferenceImage()
    {
        _overlay = new( this )
        {
            IsHitTestVisible = false
        };
        VisualChildren.Add( _overlay );
        SizeChanged += ( _, e ) =>
        {
            _overlay.Measure( e.NewSize );
            _overlay.Arrange( new Rect( e.NewSize ) );
        };
    }
    protected override void OnPropertyChanged( AvaloniaPropertyChangedEventArgs change )
    {
        base.OnPropertyChanged( change );
        if ( change.Property == RegionBrushProperty )
        {
            _overlay?.InvalidateVisual();
        }
    }
    private sealed class RegionOverlay( PdfReferenceImage owner ):Control
    {
        public override void Render( DrawingContext context )
        {
            if ( owner.Region == null || owner.RegionBrush == null )
                return;
            IBrush fill = owner.RegionBrush is ISolidColorBrush brush ? new SolidColorBrush( brush.Color, .15 ):Brushes.Transparent;
            context.DrawRectangle( fill, new Pen( owner.RegionBrush, 2 ), owner.RegionBounds );
        }
    }
}
