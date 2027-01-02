using Avalonia.Media.Imaging;

namespace Vipl.BookProof.PrintSetup;

/// <summary>One guide box of a unit: what it marks and where it lies, in micrometres from the unit's top-left corner.</summary>
public readonly record struct PrintGuide( PrintGuideKind Kind, PrintBox Box );

public enum PrintGuideKind
{
    Trim, Bleed, Text, Printable
}

/// <summary>
/// One page or sheet side of the print preview: its image at the size the view's scale gives it, and its guides drawn
/// over the image, each kind in its own color. The guides may reach outside the image, as a bleed does. A frame marks a
/// unit that differs between two compared prints.
/// </summary>
public sealed partial class PrintPreviewUnit : Panel
{
    private const double GuideThickness = 1, InnerRuleThickness = 1;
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

    internal PrintPreviewUnit( int unit, ImmutableArray<PrintGuide> guides, bool guidesShown )
    {
        Unit = unit;
        Guides = guides;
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
    public int Unit { get; }

    public ImmutableArray<PrintGuide> Guides { get; }

    public bool GuidesShown => _overlay.IsVisible;

    /// <summary>The scale the unit is shown at.</summary>
    internal double PixelsPerMicrometer { get; private set; }

    /// <summary>Whether the unit is marked as one that differs between two compared prints.</summary>
    public bool Differs { get; private set; }

    public Bitmap? Image
    {
        get => _image.Source as Bitmap;
        internal set
        {
            var shown = _image.Source as IDisposable;
            _image.Source = value;
            shown?.Dispose();
        }
    }

    /// <summary>The ink and the ground of what only one of two compared prints says, as in the text comparison.</summary>
    internal static ( string Ink, string Ground ) ChangeColors( bool before ) => before
        ? ( "Studio.Diff.DeleteText", "Studio.Diff.DeleteBackground" )
        : ( "Studio.Diff.InsertText", "Studio.Diff.InsertBackground" );

    /// <summary>
    /// Frames a unit that differs between two compared prints (#688). The paper is white in every theme, so the frame has
    /// two rules in the ink and the ground between them: one of the two stands out from the paper and one from the pane.
    /// It stays within the unit, because the page that faces it touches it and may be the same.
    /// </summary>
    internal void MarkDifferent( bool before )
    {
        var ( ink, ground ) = ChangeColors( before );
        Differs = true;
        Children.Insert( Children.IndexOf( _overlay ),
            Rule( ink, StudioLayout.Number( "PrintPreview.ChangeFrame" ), Rule( ground, InnerRuleThickness, Rule( ink, InnerRuleThickness, null ) ) ) );
        return;

        static Border Rule( string color, double thickness, Border? inside )
        {
            Border rule = new()
            {
                BorderThickness = new( thickness ),
                Child = inside,
                IsHitTestVisible = false
            };
            rule.Bind( Border.BorderBrushProperty, rule.GetResourceObservable( color ) );
            return rule;
        }
    }

    /// <summary>Gives the unit its size on screen; the image and the guides follow.</summary>
    internal void Scale( ( double Width, double Height ) points, double pixelsPerPoint )
    {
        Width = points.Width * pixelsPerPoint;
        Height = points.Height * pixelsPerPoint;
        PixelsPerMicrometer = pixelsPerPoint / PrintArtifacts.MicrometersPerPoint;
        _overlay.InvalidateVisual();
    }

    /// <summary>Where a guide lies on screen, from the unit's top-left corner.</summary>
    public Rect GuideBounds( PrintGuide guide ) =>
        new( guide.Box.Left * PixelsPerMicrometer,
            guide.Box.Top * PixelsPerMicrometer,
            Math.Max( guide.Box.Width, 0 ) * PixelsPerMicrometer,
            Math.Max( guide.Box.Height, 0 ) * PixelsPerMicrometer );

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
                var pen = guide.Kind == PrintGuideKind.Trim ? new Pen( brush ) : new Pen( brush, GuideThickness, GuideDashes );
                context.DrawRectangle( null, pen, owner.GuideBounds( guide ) );
            }
        }
    }
}
