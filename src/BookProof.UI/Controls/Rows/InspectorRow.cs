namespace Vipl.BookProof.UI.Controls;

/// <summary>
/// A label and, at the far edge, its value or editor. Both keep their width where the row has room. In a language with long words
/// the label wraps at its words, and a text that still lacks room stands under it, so that neither hides or covers the other (#521).
/// </summary>
internal sealed class InspectorRow : Grid
{
    /// <summary>The part of the row that an editor, or a text wider than the whole row, may claim from the label.</summary>
    private const double ValueShare = 0.43;

    /// <summary>The same part beside a label of one word, which would otherwise break inside the word.</summary>
    private const double ValueShareBesideWord = 0.3;

    private readonly TextBlock _label;
    private readonly Control _value;
    private bool _stacked;

    public InspectorRow( TextBlock label, Control value )
    {
        ( _label, _value ) = ( label, value );
        label.TextWrapping = TextWrapping.Wrap;
        Children.AddRange( [ label, value ] );
    }

    protected override Type StyleKeyOverride => typeof( Grid );

    protected override Size MeasureOverride( Size constraint )
    {
        _label.Measure( Size.Infinity );
        _value.Measure( Size.Infinity );
        _stacked = false;
        var room = Math.Max( 0, constraint.Width - ColumnSpacing );
        var ( label, value ) = ( _label.DesiredSize.Width, _value.DesiredSize.Width );
        if ( label + value <= room )
            return Beside();

        var words = ( _label.Text ?? "" ).Split( ' ', StringSplitOptions.RemoveEmptyEntries );
        var wrapped = words.Length > 1 ? words.Max( word => TextWidth( word, _label.FontSize ) ) : label;
        // A list of fonts can be longer than the whole row and is cut in either place, and an editor shows the rest itself.
        if ( _value is TextBlock && wrapped + value > room && value <= constraint.Width )
        {
            _stacked = true;
            _label.Measure( constraint );
            return new( Math.Max( _label.DesiredSize.Width, value ), _label.DesiredSize.Height + _value.DesiredSize.Height );
        }

        _value.Measure( new( Math.Max( room - wrapped, room * ( words.Length > 1 ? ValueShare : ValueShareBesideWord ) ), constraint.Height ) );
        _label.Measure( new( room - _value.DesiredSize.Width, constraint.Height ) );
        return Beside();

        Size Beside() => new( _label.DesiredSize.Width + ColumnSpacing + _value.DesiredSize.Width, Math.Max( _label.DesiredSize.Height, _value.DesiredSize.Height ) );
    }

    protected override Size ArrangeOverride( Size arrangeSize )
    {
        var value = Math.Min( _value.DesiredSize.Width, arrangeSize.Width );
        var line = _stacked ? _label.DesiredSize.Height : 0;
        _label.Arrange( _stacked ? new( 0, 0, arrangeSize.Width, line ) : new( 0, 0, Math.Max( 0, arrangeSize.Width - ColumnSpacing - value ), arrangeSize.Height ) );
        _value.Arrange( new( arrangeSize.Width - value, line, value, arrangeSize.Height - line ) );
        return arrangeSize;
    }
}
