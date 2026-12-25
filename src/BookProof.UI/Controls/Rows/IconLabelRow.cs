namespace Vipl.BookProof.UI.Controls;

/// <summary>A horizontal row whose last control gets the width that the others leave, so that a long caption can wrap instead of being cut (#521).</summary>
internal sealed class IconLabelRow : StackPanel
{
    protected override Type StyleKeyOverride => typeof( StackPanel );

    protected override Size MeasureOverride( Size availableSize )
    {
        var ( width, height ) = ( 0d, 0d );
        for ( var index = 0; index < Children.Count; index ++ )
        {
            var last = index == Children.Count - 1;
            Children[ index ].Measure( new( last ? Math.Max( 0, availableSize.Width - width ) : double.PositiveInfinity, availableSize.Height ) );
            var size = Children[ index ].DesiredSize;
            width += size.Width + ( last || !Children[ index ].IsVisible ? 0 : Spacing );
            height = Math.Max( height, size.Height );
        }

        return new( width, height );
    }
}
