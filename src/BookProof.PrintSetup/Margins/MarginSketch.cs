namespace Vipl.BookProof.PrintSetup;

/// <summary>
/// A sketch of margins (#416: "visual diagrams"; the V17 margin presets): the page of the profile and the text area the
/// margins leave on it, in true proportion. Mirrored margins are drawn on two facing pages, since inside and outside only
/// differ there. The page is read whenever the sketch is drawn, so a list opened later follows a changed paper.
/// </summary>
public sealed partial class MarginSketch : Control
{
    private const int FacingPages = 2;

    [ StyledProperty ]
    public partial IBrush? PageBrush { get; set; }

    [ StyledProperty ]
    public partial IBrush? EdgeBrush { get; set; }

    [ StyledProperty ]
    public partial IBrush? TextBrush { get; set; }

    [ StyledProperty ]
    public partial IBrush? TextEdgeBrush { get; set; }

    private readonly PrintMarginPreset _margins;
    private readonly Func<PrintPageSize> _page;

    static MarginSketch() => AffectsRender<MarginSketch>( PageBrushProperty, EdgeBrushProperty, TextBrushProperty, TextEdgeBrushProperty );

    internal MarginSketch( PrintMarginPreset margins, Func<PrintPageSize> page )
    {
        _margins = margins;
        _page = page;
        Width = StudioLayout.Number( "PrintMargins.SketchWidth" );
        Height = StudioLayout.Number( "PrintMargins.SketchHeight" );
        Bind( PageBrushProperty, this.GetResourceObservable( "Studio.Surface" ) );
        Bind( EdgeBrushProperty, this.GetResourceObservable( "Studio.Border" ) );
        Bind( TextBrushProperty, this.GetResourceObservable( "Studio.Selection" ) );
        Bind( TextEdgeBrushProperty, this.GetResourceObservable( "Studio.Accent" ) );
    }

    /// <summary>Each page of the sketch and the text area on it, from the sketch's top-left corner; the area is empty where the margins leave none.</summary>
    public ImmutableArray<( Rect Page, Rect Text )> Pages()
    {
        var page = _page();
        var margins = _margins.On( page.WidthMicrometers, page.HeightMicrometers );
        var count = margins.Mirrored ? FacingPages : 1;
        var scale = Math.Min( Width / ( count * page.WidthMicrometers ), Height / page.HeightMicrometers );
        var ( width, height ) = ( page.WidthMicrometers * scale, page.HeightMicrometers * scale );
        var ( left, top ) = ( ( Width - count * width ) / 2, ( Height - height ) / 2 );
        return [ .. Enumerable.Range( 0, count ).Select( Drawn ) ];

        ( Rect Page, Rect Text ) Drawn( int index )
        {
            // The facing page on the left is an even one, whose outside edge is on its left.
            var even = margins.Mirrored && index == 0;
            var ( leftEdge, rightEdge ) = even ? ( margins.Right, margins.Left ) : ( margins.Left, margins.Right );
            var box = new Rect( left + index * width, top, width, height );
            var text = new Rect( box.X + leftEdge * scale,
                box.Y + margins.Top * scale,
                Math.Max( width - ( leftEdge + rightEdge ) * scale, 0 ),
                Math.Max( height - ( margins.Top + margins.Bottom ) * scale, 0 ) );
            return ( box, text );
        }
    }

    public override void Render( DrawingContext context )
    {
        foreach ( var ( page, text ) in Pages() )
        {
            context.DrawRectangle( PageBrush, new Pen( EdgeBrush ), page );
            if ( text is { Width: > 0, Height: > 0 } )
            {
                context.DrawRectangle( TextBrush, new Pen( TextEdgeBrush ), text );
            }
        }
    }
}
