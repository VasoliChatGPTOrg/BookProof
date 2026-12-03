using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace Vipl.BookProof.App.Documents.Guides;

internal sealed partial class DesignTextBlock : SelectableTextBlock
{
    [ StyledProperty ]
    public partial TextGuideOptions? Guides { get; set; }

    internal int MarksDrawn { get; private set; }

    internal bool ReleasingFocus { get; private set; }

    protected override void OnLostFocus( FocusChangedEventArgs e )
    {
        var anchor = SelectionStart;
        var active = SelectionEnd;
        ReleasingFocus = true;
        try
        {
            base.OnLostFocus( e );
            if ( anchor != active && ( e.NewFocusedElement is null or TabItem || e.NewFocusedElement is Visual target &&
                target.GetSelfAndVisualAncestors().Any( control => control is Button or SplitButton or MenuItem or ComboBox ) ) )
            {
                SetCurrentValue( SelectionStartProperty, anchor );
                SetCurrentValue( SelectionEndProperty, active );
            }
        }
        finally
        {
            ReleasingFocus = false;
        }
    }

    protected override Type StyleKeyOverride => typeof( SelectableTextBlock );

    static DesignTextBlock() => AffectsRender<DesignTextBlock>( GuidesProperty );

    protected override void RenderTextLayout( DrawingContext context, Point origin )
    {
        base.RenderTextLayout( context, origin );
        MarksDrawn = TextGuidePainter.Draw( context, this, TextLayout, Inlines?.Text ?? Text ?? "", origin, FontSize, Guides );
    }
}
