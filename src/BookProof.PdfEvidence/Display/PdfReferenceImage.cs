namespace Vipl.BookProof.PdfEvidence;

public sealed partial class PdfReferenceImage : Image
{
    [ StyledProperty ]
    public partial IBrush? RegionBrush { get; set; }

    /// <summary>The width of a rectangle's outline; a label's rectangle is drawn this far outside its words so the outline does not cover them.</summary>
    private const double OutlineThickness = 2;

    private readonly RegionOverlay _overlay;
    private PdfReferenceRegion? _region;

    public PdfReferenceRegion? Region
    {
        get => _region;
        set
        {
            _region = value;
            _overlay.InvalidateVisual();
        }
    }

    public Rect RegionBounds => _region is { } r ? OnImage( new( r.X, r.Y, r.Width, r.Height ) ) : default;

    /// <summary>
    /// Where a reference label was read on this page, as fractions of the page (0 at the left and top, 1 at the right and bottom); drawn
    /// as a dashed outline so it is told apart from the manual reference rectangle.
    /// </summary>
    public Rect? LabelEvidence
    {
        get;
        set
        {
            field = value;
            _overlay.InvalidateVisual();
        }
    }

    /// <summary>
    /// The lines of the passage that the books show (#740), as fractions of the page; each is tinted and underlined, which tells them apart
    /// from the outlined rectangles without relying on color.
    /// </summary>
    public ImmutableArray<Rect> Passage
    {
        get;
        set
        {
            field = value;
            _overlay.InvalidateVisual();
        }
    } = [];

    public Rect LabelEvidenceBounds => LabelEvidence is { } fractions ? OnImage( fractions ) : default;

    /// <summary>A rectangle given as fractions of the page, in the image's own coordinates.</summary>
    private Rect OnImage( Rect fractions ) => new( fractions.X * Bounds.Width, fractions.Y * Bounds.Height, fractions.Width * Bounds.Width, fractions.Height * Bounds.Height );

    /// <summary>Scrolls the smallest distance that shows a part of the page, given as fractions of it.</summary>
    public void Reveal( Rect fractions )
    {
        UpdateLayout();
        this.BringIntoView( OnImage( fractions ).Inflate( RevealMargin ) );
        UpdateLayout();
    }

    /// <summary>Text around a revealed part of the page that stays in view with it, in device-independent pixels.</summary>
    private const double RevealMargin = 24;

    public PdfReferenceImage()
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
            _overlay.InvalidateVisual();
        }
    }

    private sealed class RegionOverlay( PdfReferenceImage owner ) : Control
    {
        public override void Render( DrawingContext context )
        {
            if ( owner.RegionBrush is null )
                return;

            IBrush fill = owner.RegionBrush is ISolidColorBrush brush ? new SolidColorBrush( brush.Color, .15 ) : Brushes.Transparent;
            foreach ( var line in owner.Passage.Select( owner.OnImage ) )
            {
                context.FillRectangle( fill, line );
                context.FillRectangle( owner.RegionBrush, new( line.X, line.Bottom, line.Width, OutlineThickness ) );
            }

            if ( owner.Region is not null )
            {
                context.DrawRectangle( fill, new Pen( owner.RegionBrush, OutlineThickness ), owner.RegionBounds );
            }

            if ( owner.LabelEvidence is not null )
            {
                context.DrawRectangle( null,
                    new Pen( owner.RegionBrush, OutlineThickness )
                    {
                        DashStyle = DashStyle.Dash
                    },
                    owner.LabelEvidenceBounds.Inflate( OutlineThickness ) );
            }
        }
    }
}
