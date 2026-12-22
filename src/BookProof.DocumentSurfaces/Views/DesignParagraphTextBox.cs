using AngleSharp.Dom;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Media.TextFormatting;
using Avalonia.Utilities;
using Avalonia.VisualTree;

namespace Vipl.BookProof.DocumentSurfaces;

public readonly record struct DesignInlineSpan( int Start, int End, FontWeight? Weight, FontStyle? Slant, TextDecorationCollection? Decorations, BaselineAlignment Baseline )
{
    public Typeface ApplyTo( Typeface typeface ) => new( typeface.FontFamily, Slant ?? typeface.Style, Weight ?? typeface.Weight, typeface.Stretch );
}

public sealed partial class DesignParagraphTextBox : TextBox
{
    [ StyledProperty( DefaultMember = nameof( NoInlineStyles ) ) ]
    public partial IReadOnlyList<DesignInlineSpan> InlineStyles { get; set; }

    [ StyledProperty( typeof( TextBlock ) ) ]
    public partial TextDecorationCollection? TextDecorations { get; set; }

    [ StyledProperty( typeof( DesignTextBlock ) ) ]
    public partial TextGuideOptions? Guides { get; set; }

    private static IReadOnlyList<DesignInlineSpan> NoInlineStyles => [];

    private readonly bool _uniformTypography;

    /// <summary>Whether a finger holds a word of the text. Moving it then selects further.</summary>
    private bool _wordHeld;

    protected override Type StyleKeyOverride => typeof( TextBox );

    /// <summary>Whether an input method still composes text here. Its keys belong to the composition and do not edit the paragraph.</summary>
    public bool Composing => this.GetVisualDescendants().OfType<TextPresenter>().Any( presenter => !string.IsNullOrEmpty( presenter.PreeditText ) );

    public DesignParagraphTextBox( IElement element, SelectableTextBlock display, bool uniformTypography )
    {
        _uniformTypography = uniformTypography;
        Classes.Add( StudioClasses.DesignParagraph );
        IsUndoEnabled = false;
        ClearSelectionOnLostFocus = false;
        Text = DesignDocument.EditingText( element );
        CopyPresentation( display );
        AcceptsReturn = element.LocalName == HtmlTags.Preformatted;
        IsVisible = false;
        RefreshInlineStyles( element );
    }

    private void CopyPresentation( SelectableTextBlock display )
    {
        FontFamily = display.FontFamily;
        FontSize = display.FontSize;
        FontWeight = display.FontWeight;
        FontStyle = display.FontStyle;
        FontStretch = display.FontStretch;
        Foreground = display.Foreground;
        CaretBrush = display.Foreground;
        Background = display.Background ?? Brushes.Transparent;
        TextAlignment = display.TextAlignment;
        TextDecorations = display.TextDecorations;
        TextWrapping = display.TextWrapping;
        LineHeight = display.LineHeight;
        Guides = ( display as DesignTextBlock )?.Guides;
    }

    protected override void OnHolding( HoldingRoutedEventArgs e )
    {
        base.OnHolding( e );
        _wordHeld = e.HoldingState != HoldingState.Completed;
    }

    /// <summary>
    /// A finger that moves over the text scrolls the document, or nobody could scroll past a paragraph that fills a phone (#573). The text box would drag its
    /// caret along, which has a handle for that.
    /// </summary>
    protected override void OnPointerMoved( PointerEventArgs e )
    {
        if ( _wordHeld || e.Pointer.Type == PointerType.Mouse )
        {
            base.OnPointerMoved( e );
        }
    }

    protected override void OnPointerReleased( PointerReleasedEventArgs e )
    {
        base.OnPointerReleased( e );
        _wordHeld = false;
    }

    public void RefreshInlineStyles( IElement element )
    {
        var spans = new List<DesignInlineSpan>();
        foreach ( var ( node, start ) in DesignDocument.EditingTextNodes( element ) )
        {
            var end = start + node.Data.Length;
            if ( start >= end )
                continue;
            var ( weight, slant, decorations, baseline ) = DesignTextRenderer.InlineTypography( node, element, _uniformTypography );
            spans.Add( new( start, end, weight, slant, decorations, baseline ) );
        }

        InlineStyles = spans;
    }
}

public sealed partial class DesignParagraphPresenter : TextPresenter
{
    private Size _constraint;

    static DesignParagraphPresenter()
    {
        InlineStylesProperty.Changed.AddClassHandler<DesignParagraphPresenter>( ( presenter, _ ) => presenter.InvalidateTextLayout() );
        TextDecorationsProperty.Changed.AddClassHandler<DesignParagraphPresenter>( ( presenter, _ ) => presenter.InvalidateTextLayout() );
    }

    [ StyledProperty( typeof( DesignParagraphTextBox ) ) ]
    public partial IReadOnlyList<DesignInlineSpan> InlineStyles { get; set; }

    [ StyledProperty( typeof( TextBlock ) ) ]
    public partial TextDecorationCollection? TextDecorations { get; set; }

    protected override Size MeasureOverride( Size availableSize )
    {
        _constraint = availableSize;
        return base.MeasureOverride( availableSize );
    }

    protected override Size ArrangeOverride( Size finalSize )
    {
        if ( !LayoutValue.Unchanged( _constraint.Width, finalSize.Width ) )
        {
            _constraint = new( Math.Ceiling( finalSize.Width ), double.PositiveInfinity );
        }
        return base.ArrangeOverride( finalSize );
    }

    protected override TextLayout CreateTextLayout()
    {
        var text = Text ?? "";
        var typeface = new Typeface( FontFamily, FontStyle, FontWeight, FontStretch );
        var styles = new List<ValueSpan<TextRunProperties>>();
        if ( PreeditText is { Length: > 0 } preedit )
        {
            var caret = Math.Clamp( CaretIndex, 0, text.Length );
            AppendStyles( 0, caret, Foreground );
            var inline = InlineStyles.FirstOrDefault( span => span.Start < caret && caret <= span.End );
            var compositionDecorations = StylePresentation.MergeDecorations( TextDecorations, inline.Decorations, Avalonia.Media.TextDecorations.Underline );
            var composition = new GenericTextRunProperties( inline.ApplyTo( typeface ), FontSize, compositionDecorations, Foreground, baselineAlignment: inline.Baseline, fontFeatures: FontFeatures );
            styles.Add( new( caret, preedit.Length, composition ) );
            AppendStyles( caret, text.Length, Foreground, preedit.Length );
            text = text.Insert( caret, preedit );
        }
        else if ( ShowSelectionHighlight && SelectionForegroundBrush is { } selection && SelectionStart != SelectionEnd )
        {
            var start = Math.Min( SelectionStart, SelectionEnd );
            var end = Math.Max( SelectionStart, SelectionEnd );
            AppendStyles( 0, start, Foreground );
            AppendStyles( start, end, selection );
            AppendStyles( end, text.Length, Foreground );
        }
        else
        {
            AppendStyles( 0, text.Length, Foreground );
        }

        return new( text,
            typeface,
            FontSize,
            Foreground,
            TextAlignment,
            TextWrapping,
            textDecorations: TextDecorations,
            flowDirection: FlowDirection,
            maxWidth: LayoutLimit( _constraint.Width ),
            maxHeight: LayoutLimit( _constraint.Height ),
            lineHeight: LineHeight,
            letterSpacing: LetterSpacing,
            fontFeatures: FontFeatures,
            textStyleOverrides: styles );

        void AppendStyles( int start, int end, IBrush? brush, int shift = 0 )
        {
            styles.AddRange(
                from span in InlineStyles
                let first = Math.Max( start, span.Start )
                let last = Math.Min( end, span.End )
                where first < last
                let decorations = StylePresentation.MergeDecorations( TextDecorations, span.Decorations )
                let properties = new GenericTextRunProperties( span.ApplyTo( typeface ), FontSize, decorations, brush, baselineAlignment: span.Baseline, fontFeatures: FontFeatures )
                select new ValueSpan<TextRunProperties>( first + shift, last - first, properties ) );
        }
    }

    private static double LayoutLimit( double limit ) => limit == 0 ? double.PositiveInfinity : limit;
}
