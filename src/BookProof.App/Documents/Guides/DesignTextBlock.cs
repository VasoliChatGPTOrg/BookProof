using Avalonia.Media.TextFormatting;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace Vipl.BookProof.App.Documents.Guides;

internal sealed partial class DesignTextBlock : SelectableTextBlock
{
    [ StyledProperty ]
    public partial TextGuideOptions? Guides { get; set; }

    internal int MarksDrawn { get; private set; }

    /// <summary>The reader's annotations on this block's text, as display ranges; drawing them never changes the text or its layout.</summary>
    internal IReadOnlyList<AnnotationMark> Annotations
    {
        get => field;
        set
        {
            field = value;
            InvalidateVisual();
        }
    } = [];

    internal int AnnotationsDrawn { get; private set; }

    /// <summary>The reader's ink on this block, in the order it was drawn; drawing it never changes the text or its layout.</summary>
    internal IReadOnlyList<InkMark> Strokes
    {
        get => field;
        set
        {
            field = value;
            InvalidateVisual();
        }
    } = [];

    internal int StrokesDrawn { get; private set; }

    /// <summary>
    /// Whether the whole box takes pointer input, so a stroke can start beside or below the letters; otherwise only the
    /// text itself is hit, as for any text block.
    /// </summary>
    internal bool TakesInk
    {
        get => field;
        set
        {
            if ( field == value )
                return;
            field = value;
            InvalidateVisual();
        }
    }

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
        if ( TakesInk )
        {
            context.FillRectangle( Brushes.Transparent, new Rect( Bounds.Size ) );
        }

        var behindText = InkMark.Draw( context, Bounds.Size, Strokes, behindText: true );
        AnnotationsDrawn = AnnotationMark.Draw( context, TextLayout, Annotations, origin );
        base.RenderTextLayout( context, origin );
        MarksDrawn = TextGuidePainter.Draw( context, this, TextLayout, Inlines?.Text ?? Text ?? "", origin, FontSize, Guides );
        StrokesDrawn = behindText + InkMark.Draw( context, Bounds.Size, Strokes, behindText: false );
    }
}

/// <summary>One annotation drawn on a Design block: a translucent highlight behind the text, or an underline below it.</summary>
internal readonly record struct AnnotationMark( int Start, int Length, AnnotationKind Kind, IBrush Brush )
{
    /// <summary>Opacity of a highlight, so the text stays readable over its color.</summary>
    private const double HighlightOpacity = .4;

    internal static int Draw( DrawingContext context, TextLayout layout, IReadOnlyList<AnnotationMark> marks, Point origin )
    {
        var drawn = 0;
        foreach ( var mark in marks )
        {
            foreach ( var rectangle in layout.HitTestTextRange( mark.Start, mark.Length ) )
            {
                var bounds = rectangle.Translate( new Vector( origin.X, origin.Y ) );
                if ( mark.Kind == AnnotationKind.Underline )
                {
                    context.DrawLine( new Pen( mark.Brush, 2 ), bounds.BottomLeft, bounds.BottomRight );
                }
                else
                {
                    using ( context.PushOpacity( HighlightOpacity ) )
                    {
                        context.FillRectangle( mark.Brush, bounds );
                    }
                }

                drawn ++;
            }
        }

        return drawn;
    }
}
