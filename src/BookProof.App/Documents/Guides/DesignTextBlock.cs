using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace Vipl.BookProof.App.Documents.Guides;

internal sealed partial class DesignTextBlock : SelectableTextBlock
{
    [ StyledProperty ]
    public partial TextGuideOptions? Guides { get; set; }

    internal int MarksDrawn { get; private set; }

    private readonly SuppressionScope _releasingFocus = new();

    /// <summary>Whether this block is losing focus, while the selection it keeps for a command must not be remembered as a new one.</summary>
    internal bool ReleasingFocus => _releasingFocus.Suppressed;

    protected override void OnLostFocus( FocusChangedEventArgs e )
    {
        var anchor = SelectionStart;
        var active = SelectionEnd;
        using ( _releasingFocus.Enter() )
        {
            base.OnLostFocus( e );
            if ( anchor != active && ( e.NewFocusedElement is null or TabItem || e.NewFocusedElement is Visual target &&
                target.GetSelfAndVisualAncestors().Any( control => control is Button or SplitButton or MenuItem or ComboBox ) ) )
            {
                SetCurrentValue( SelectionStartProperty, anchor );
                SetCurrentValue( SelectionEndProperty, active );
            }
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
