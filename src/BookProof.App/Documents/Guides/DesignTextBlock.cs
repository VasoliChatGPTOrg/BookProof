namespace BookProof.App.Documents.Guides;

internal sealed partial class DesignTextBlock : SelectableTextBlock
{
    [ StyledProperty ]
    public partial TextGuideOptions? Guides { get; set; }

    internal int MarksDrawn { get; private set; }

    protected override Type StyleKeyOverride => typeof( SelectableTextBlock );

    static DesignTextBlock() => AffectsRender<DesignTextBlock>( GuidesProperty );

    protected override void RenderTextLayout( DrawingContext context, Point origin )
    {
        base.RenderTextLayout( context, origin );
        MarksDrawn = TextGuidePainter.Draw( context, this, TextLayout, Inlines?.Text ?? Text ?? "", origin, FontSize, Guides );
    }
}
