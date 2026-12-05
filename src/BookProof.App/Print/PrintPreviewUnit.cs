using Avalonia.Media.Imaging;

namespace Vipl.BookProof.App.Print;

/// <summary>One guide box of a unit: what it marks and where it lies, in micrometres from the unit's top-left corner.</summary>
internal readonly record struct PrintGuide( PrintGuideKind Kind, PrintBox Box );

internal enum PrintGuideKind
{
    Trim, Bleed, Text, Printable
}

/// <summary>
/// One page or sheet side of the print preview: its image at the size the view's scale gives it, and its guides drawn
/// over the image, each kind in its own color. The guides may reach outside the image, as a bleed does.
/// </summary>
internal sealed partial class PrintPreviewUnit : Panel
{
    private const double GuideThickness = 1;
    private static readonly DashStyle GuideDashes = new( [ 4, 3 ], 0 );

    [ StyledProperty ]
    public partial IBrush? TrimBrush { get; set; }

    [ StyledProperty ]
    public partial IBrush? BleedBrush { get; set; }

    [ StyledProperty ]
    public partial IBrush? TextBrush { get; set; }

    [ StyledProperty ]
    public partial IBrush? PrintableBrush { get; set; }

    private readonly Image _image = new()
    {
        Stretch = Stretch.Fill
    };

    private readonly GuideOverlay _overlay;
    private double _pixelsPerMicrometer;

    internal PrintPreviewUnit( int unit, ImmutableArray<PrintGuide> guides, bool guidesShown )
    {
        Unit = unit;
        Guides = guides;
        Classes.Add( "studio-print-preview-unit" );
        ClipToBounds = false;
        _overlay = new( this )
        {
            IsHitTestVisible = false,
            IsVisible = guidesShown,
            ClipToBounds = false
        };
        Children.Add( _image );
        Children.Add( _overlay );
        Bind( TrimBrushProperty, this.GetResourceObservable( "Studio.Border" ) );
        Bind( BleedBrushProperty, this.GetResourceObservable( "Studio.Danger" ) );
        Bind( TextBrushProperty, this.GetResourceObservable( "Studio.Accent" ) );
        Bind( PrintableBrushProperty, this.GetResourceObservable( "Studio.Success" ) );
    }

    /// <summary>The zero-based page or side the unit shows.</summary>
    internal int Unit { get; }

    internal ImmutableArray<PrintGuide> Guides { get; }

    internal bool GuidesShown => _overlay.IsVisible;

    internal Bitmap? Image
    {
        get => _image.Source as Bitmap;
        set
        {
            var shown = _image.Source as IDisposable;
            _image.Source = value;
            shown?.Dispose();
        }
    }

    /// <summary>Gives the unit its size on screen; the image and the guides follow.</summary>
    internal void Scale( Size points, double pixelsPerPoint )
    {
        Width = points.Width * pixelsPerPoint;
        Height = points.Height * pixelsPerPoint;
        _pixelsPerMicrometer = pixelsPerPoint / PrintArtifacts.MicrometersPerPoint;
        _overlay.InvalidateVisual();
    }

    /// <summary>Where a guide lies on screen, from the unit's top-left corner.</summary>
    internal Rect GuideBounds( PrintGuide guide ) =>
        new( guide.Box.Left * _pixelsPerMicrometer,
            guide.Box.Top * _pixelsPerMicrometer,
            Math.Max( guide.Box.Width, 0 ) * _pixelsPerMicrometer,
            Math.Max( guide.Box.Height, 0 ) * _pixelsPerMicrometer );

    protected override void OnPropertyChanged( AvaloniaPropertyChangedEventArgs change )
    {
        base.OnPropertyChanged( change );
        if ( change.Property == TrimBrushProperty || change.Property == BleedBrushProperty || change.Property == TextBrushProperty || change.Property == PrintableBrushProperty )
        {
            _overlay.InvalidateVisual();
        }
    }

    private IBrush? BrushOf( PrintGuideKind kind ) => kind switch
    {
        PrintGuideKind.Bleed => BleedBrush,
        PrintGuideKind.Text => TextBrush,
        PrintGuideKind.Printable => PrintableBrush,
        _ => TrimBrush
    };

    private sealed class GuideOverlay( PrintPreviewUnit owner ) : Control
    {
        public override void Render( DrawingContext context )
        {
            foreach ( var guide in owner.Guides )
            {
                if ( owner.BrushOf( guide.Kind ) is not { } brush || guide.Box.IsEmpty )
                    continue;

                // The trim is the edge of the page itself and is drawn solid; every other guide is dashed.
                var pen = guide.Kind == PrintGuideKind.Trim ? new Pen( brush, GuideThickness ) : new Pen( brush, GuideThickness, GuideDashes );
                context.DrawRectangle( null, pen, owner.GuideBounds( guide ) );
            }
        }
    }
}
