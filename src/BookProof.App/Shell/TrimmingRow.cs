namespace Vipl.BookProof.App.Shell;

/// <summary>
/// A row whose items keep their own width except one, which takes what is left and trims its text. Items after the
/// trimming one stay beside it instead of moving to the far edge, so a badge follows the name it qualifies.
/// </summary>
internal sealed class TrimmingRow : Panel
{
    private readonly Control _trimmed;

    internal TrimmingRow( Control trimmed, params Control[] items )
    {
        _trimmed = trimmed;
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

        _trimmed.Measure( new Size( Math.Max( 0, availableSize.Width - fixedWidth ), availableSize.Height ) );
        return new Size( fixedWidth + _trimmed.DesiredSize.Width, Math.Max( height, _trimmed.DesiredSize.Height ) );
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
