namespace Vipl.BookProof.UI.Controls;

/// <summary>
/// A row whose items keep their own width except one, which takes what is left and trims its text. Items after the
/// trimming one stay beside it instead of moving to the far edge, so a badge follows the name it qualifies. Where even
/// the other items need more than the row has, the first ones come first: a text or a row like this one is shortened and
/// any other item that does not fit is left out, so that nothing pushes the controls beside the row out of view (#471).
/// </summary>
public sealed class TrimmingRow : Panel
{
    private readonly Control _trimmed;

    public TrimmingRow( Control trimmed, params Control[] items )
    {
        _trimmed = trimmed;
        ClipToBounds = true;
        Children.AddRange( items );
    }

    protected override Size MeasureOverride( Size availableSize )
    {
        var fixedWidth = 0d;
        var height = 0d;
        foreach ( var child in Children.Where( child => child != _trimmed ) )
        {
            child.Measure( new Size( double.PositiveInfinity, availableSize.Height ) );
            fixedWidth += child.DesiredSize.Width;
            height = Math.Max( height, child.DesiredSize.Height );
        }

        if ( fixedWidth > availableSize.Width )
            return MeasureInOrder( availableSize );

        _trimmed.Measure( new Size( Math.Max( 0, availableSize.Width - fixedWidth ), availableSize.Height ) );
        return new Size( fixedWidth + _trimmed.DesiredSize.Width, Math.Max( height, _trimmed.DesiredSize.Height ) );
    }

    private Size MeasureInOrder( Size availableSize )
    {
        var left = availableSize.Width;
        var height = 0d;
        foreach ( var child in Children )
        {
            var fits = child != _trimmed && ( child is TextBlock or TrimmingRow || child.DesiredSize.Width <= left );
            child.Measure( new Size( fits ? left : 0, availableSize.Height ) );
            left = Math.Max( 0, left - child.DesiredSize.Width );
            height = Math.Max( height, child.DesiredSize.Height );
        }
        return new Size( availableSize.Width - left, height );
    }

    protected override Size ArrangeOverride( Size finalSize )
    {
        var left = 0d;
        foreach ( var child in Children )
        {
            var width = Math.Min( child.DesiredSize.Width, Math.Max( 0, finalSize.Width - left ) );
            child.Arrange( new Rect( left, 0, width, finalSize.Height ) );
            left += width;
        }
        return finalSize;
    }
}
