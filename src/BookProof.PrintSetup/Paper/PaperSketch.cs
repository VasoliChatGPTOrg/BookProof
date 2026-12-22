namespace Vipl.BookProof.PrintSetup;

/// <summary>
/// A sketch of a paper size (#415: "preview"): the paper as it lies, in true proportion, and beside it in the same scale the
/// outline of an A4 page, so that a person sees how large the size is and not only what shape it has.
/// </summary>
public sealed partial class PaperSketch : Control
{
    /// <summary>The page every size is compared with.</summary>
    private const string Reference = "A4";

    [ StyledProperty ]
    public partial IBrush? PaperBrush { get; set; }

    [ StyledProperty ]
    public partial IBrush? EdgeBrush { get; set; }

    [ StyledProperty ]
    public partial IBrush? ReferenceBrush { get; set; }

    static PaperSketch() => AffectsRender<PaperSketch>( PaperBrushProperty, EdgeBrushProperty, ReferenceBrushProperty );

    internal PaperSketch( PaperChoice paper )
    {
        Paper = paper;
        Width = Height = StudioLayout.Number( "PaperCatalog.SketchSize" );
        Bind( PaperBrushProperty, this.GetResourceObservable( "Studio.Selection" ) );
        Bind( EdgeBrushProperty, this.GetResourceObservable( "Studio.Accent" ) );
        Bind( ReferenceBrushProperty, this.GetResourceObservable( "Studio.Muted" ) );
    }

    /// <summary>The paper that is drawn.</summary>
    public PaperChoice Paper
    {
        get;
        set
        {
            field = value;
            InvalidateVisual();
        }
    }

    /// <summary>The paper and the A4 outline as drawn: both stand on the bottom left corner, and the larger one fills the sketch.</summary>
    public ( Rect Paper, Rect Reference ) Boxes()
    {
        PaperChoice reference = new( PaperCatalog.Resolve( Reference )!, false );
        var longest = new[]
        {
            Paper.WidthMicrometers, Paper.HeightMicrometers, reference.WidthMicrometers, reference.HeightMicrometers
        }.Max();
        var scale = Width / longest;
        return ( Box( Paper ), Box( reference ) );

        Rect Box( PaperChoice paper )
        {
            var height = paper.HeightMicrometers * scale;
            return new( 0, Height - height, paper.WidthMicrometers * scale, height );
        }
    }

    public override void Render( DrawingContext context )
    {
        var ( paper, reference ) = Boxes();
        context.DrawRectangle( PaperBrush, new Pen( EdgeBrush ), paper );
        context.DrawRectangle( null, new Pen( ReferenceBrush, dashStyle: DashStyle.Dash ), reference );
    }
}
