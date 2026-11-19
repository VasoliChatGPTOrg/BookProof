using AngleSharp.Dom;
using Avalonia.Controls.Presenters;
using Avalonia.Media.TextFormatting;
using Avalonia.Utilities;

namespace BookProof.App.Documents;

internal readonly record struct DesignInlineSpan( int Start, int End, FontWeight? Weight, FontStyle? Slant )
{
    internal Typeface ApplyTo( Typeface typeface ) => new( typeface.FontFamily, Slant ?? typeface.Style, Weight ?? typeface.Weight, typeface.Stretch );
}

internal sealed class DesignParagraphTextBox : TextBox
{
    public static readonly StyledProperty<IReadOnlyList<DesignInlineSpan>> InlineStylesProperty =
        AvaloniaProperty.Register<DesignParagraphTextBox, IReadOnlyList<DesignInlineSpan>>( nameof( InlineStyles ), [] );
    public static readonly StyledProperty<TextDecorationCollection?> TextDecorationsProperty =
        TextBlock.TextDecorationsProperty.AddOwner<DesignParagraphTextBox>();

    public IReadOnlyList<DesignInlineSpan> InlineStyles
    {
        get => GetValue( InlineStylesProperty );
        set => SetValue( InlineStylesProperty, value );
    }

    public TextDecorationCollection? TextDecorations
    {
        get => GetValue( TextDecorationsProperty );
        set => SetValue( TextDecorationsProperty, value );
    }

    protected override Type StyleKeyOverride => typeof( TextBox );

    internal DesignParagraphTextBox( IElement element, SelectableTextBlock display )
    {
        Classes.Add( "studio-design-paragraph" );
        IsUndoEnabled = false;
        ClearSelectionOnLostFocus = false;
        Text = element.TextContent;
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
        AcceptsReturn = true;
        IsVisible = false;
        RefreshInlineStyles( element );
    }

    internal void RefreshInlineStyles( IElement element )
    {
        var spans = new List<DesignInlineSpan>();
        var start = 0;
        foreach ( var node in DesignDocument.TextNodes( element ) )
        {
            var end = start + node.Data.Length;
            if ( start < end )
            {
                var ( weight, slant ) = DesignTextRenderer.InlineTypography( node, element );
                spans.Add( new( start, end, weight, slant ) );
            }
            start = end;
        }

        InlineStyles = spans;
    }
}

internal sealed class DesignParagraphPresenter : TextPresenter
{
    public static readonly StyledProperty<IReadOnlyList<DesignInlineSpan>> InlineStylesProperty =
        DesignParagraphTextBox.InlineStylesProperty.AddOwner<DesignParagraphPresenter>();
    public static readonly StyledProperty<TextDecorationCollection?> TextDecorationsProperty =
        TextBlock.TextDecorationsProperty.AddOwner<DesignParagraphPresenter>();

    private Size _constraint;

    static DesignParagraphPresenter()
    {
        InlineStylesProperty.Changed.AddClassHandler<DesignParagraphPresenter>( ( presenter, _ ) => presenter.InvalidateTextLayout() );
        TextDecorationsProperty.Changed.AddClassHandler<DesignParagraphPresenter>( ( presenter, _ ) => presenter.InvalidateTextLayout() );
    }

    public IReadOnlyList<DesignInlineSpan> InlineStyles
    {
        get => GetValue( InlineStylesProperty );
        set => SetValue( InlineStylesProperty, value );
    }

    public TextDecorationCollection? TextDecorations
    {
        get => GetValue( TextDecorationsProperty );
        set => SetValue( TextDecorationsProperty, value );
    }

    protected override Size MeasureOverride( Size availableSize )
    {
        _constraint = availableSize;
        return base.MeasureOverride( availableSize );
    }

    protected override Size ArrangeOverride( Size finalSize )
    {
        if ( _constraint.Width != finalSize.Width )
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
            var composition = new GenericTextRunProperties( inline.ApplyTo( typeface ), FontSize, Avalonia.Media.TextDecorations.Underline, Foreground, fontFeatures: FontFeatures );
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
            foreach ( var span in InlineStyles )
            {
                var first = Math.Max( start, span.Start );
                var last = Math.Min( end, span.End );
                if ( first >= last )
                    continue;
                var properties = new GenericTextRunProperties( span.ApplyTo( typeface ), FontSize, TextDecorations, brush, fontFeatures: FontFeatures );
                styles.Add( new( first + shift, last - first, properties ) );
            }
        }
    }

    private static double LayoutLimit( double limit ) => limit == 0 ? double.PositiveInfinity : limit;
}
