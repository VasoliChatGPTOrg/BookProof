namespace Vipl.BookProof.UI.Controls;

/// <summary>
/// A label and, at the far edge, its value or editor. Both keep their width where the row has room. In a language with long words
/// the value still gets a good part of the row and the label wraps, so that neither hides or covers the other (#521).
/// </summary>
internal sealed class InspectorRow : Grid
{
    /// <summary>The part of the row that a value wider than the rest may claim from the label.</summary>
    private const double ValueShare = 0.43;

    /// <summary>The same part beside a label of one word, which would otherwise break inside the word.</summary>
    private const double ValueShareBesideWord = 0.3;

    private readonly TextBlock _label;
    private readonly Control _value;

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
        var room = Math.Max( 0, constraint.Width - ColumnSpacing );
        var ( label, value ) = ( _label.DesiredSize.Width, _value.DesiredSize.Width );
        if ( label + value <= room )
            return Whole();

        value = Math.Max( room - label, Math.Min( value, room * ( _label.Text?.Contains( ' ' ) is true ? ValueShare : ValueShareBesideWord ) ) );
        _value.Measure( new( value, constraint.Height ) );
        _label.Measure( new( room - _value.DesiredSize.Width, constraint.Height ) );
        return Whole();

        Size Whole() => new( _label.DesiredSize.Width + ColumnSpacing + _value.DesiredSize.Width, Math.Max( _label.DesiredSize.Height, _value.DesiredSize.Height ) );
    }

    protected override Size ArrangeOverride( Size arrangeSize )
    {
        var value = Math.Min( _value.DesiredSize.Width, arrangeSize.Width );
        _label.Arrange( new( 0, 0, Math.Max( 0, arrangeSize.Width - ColumnSpacing - value ), arrangeSize.Height ) );
        _value.Arrange( new( arrangeSize.Width - value, 0, value, arrangeSize.Height ) );
        return arrangeSize;
    }
}
