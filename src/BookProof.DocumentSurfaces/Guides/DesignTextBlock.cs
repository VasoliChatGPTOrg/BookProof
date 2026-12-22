using Avalonia.Input;
using Avalonia.Media.TextFormatting;
using Avalonia.VisualTree;

namespace Vipl.BookProof.DocumentSurfaces;

public sealed partial class DesignTextBlock : SelectableTextBlock
{
    [ StyledProperty ]
    public partial TextGuideOptions? Guides { get; set; }

    public int MarksDrawn { get; private set; }

    /// <summary>The reader's annotations on this block's text, as display ranges; drawing them never changes the text or its layout.</summary>
    public IReadOnlyList<AnnotationMark> Annotations
    {
        get;
        set
        {
            field = value;
            InvalidateVisual();
        }
    } = [];

    public static IBrush AnnotationBrush( Control theme, string color ) =>
        theme.FindResource( theme.ActualThemeVariant, "Studio.Annotation." + char.ToUpperInvariant( color[ 0 ] ) + color[ 1 .. ] ) as IBrush ?? Brushes.Yellow;

    /// <summary>Gives a Design block the marks of the annotations on its text, in display offsets.</summary>
    public void ShowAnnotations( int index, IEnumerable<AnnotationSpan> spans, Func<string, IBrush> brush )
    {
        Annotations = [ .. spans
            .Where( span => span.BlockIndex == index )
            .Select( span =>
            {
                var start = DesignTextSelection.DisplayOffset( this, span.Start );
                return new AnnotationMark( start, DesignTextSelection.DisplayOffset( this, span.End ) - start, span.Annotation.Kind, brush( span.Annotation.Color ) );
            } ) ];
    }

    public int AnnotationsDrawn { get; private set; }

    /// <summary>The reader's ink on this block, in the order it was drawn; drawing it never changes the text or its layout.</summary>
    public IReadOnlyList<InkMark> Strokes
    {
        get;
        set
        {
            field = value;
            InvalidateVisual();
        }
    } = [];

    public int StrokesDrawn { get; private set; }

    /// <summary>
    /// Whether the whole box takes pointer input, so a stroke can start beside or below the letters; otherwise only the
    /// text itself is hit, as for any text block.
    /// </summary>
    public bool TakesInk
    {
        get;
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
    public bool ReleasingFocus => _releasingFocus.Suppressed;

    private DesignTouchSelection? _touch;

    /// <summary>Only a mouse draws a selection. A finger may be about to scroll, so its tap and its hold select.</summary>
    protected override void OnPointerPressed( PointerPressedEventArgs e )
    {
        if ( e.Pointer.Type == PointerType.Mouse )
        {
            base.OnPointerPressed( e );
            return;
        }

        _touch ??= new( this );
        _touch.Begin( e );
    }

    protected override void OnPointerMoved( PointerEventArgs e )
    {
        if ( e.Pointer.Type == PointerType.Mouse )
        {
            base.OnPointerMoved( e );
        }
    }

    protected override void OnLostFocus( FocusChangedEventArgs e )
    {
        var anchor = SelectionStart;
        var active = SelectionEnd;
        using ( _releasingFocus.Enter() )
        {
            base.OnLostFocus( e );
            var keepsSelection = e.NewFocusedElement is null or TabItem || e.NewFocusedElement is Visual target &&
                target.GetSelfAndVisualAncestors().Any( control => control is Button or SplitButton or MenuItem or ComboBox );
            if ( anchor == active || !keepsSelection )
                return;
            SetCurrentValue( SelectionStartProperty, anchor );
            SetCurrentValue( SelectionEndProperty, active );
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
public readonly record struct AnnotationMark( int Start, int Length, AnnotationKind Kind, IBrush Brush )
{
    /// <summary>Opacity of a highlight, so the text stays readable over its color.</summary>
    private const double HighlightOpacity = .4;

    public static int Draw( DrawingContext context, TextLayout layout, IReadOnlyList<AnnotationMark> marks, Point origin )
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
