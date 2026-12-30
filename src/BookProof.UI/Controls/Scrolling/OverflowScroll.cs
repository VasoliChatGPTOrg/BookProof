namespace Vipl.BookProof.UI.Controls;

/// <summary>A part of a dialog or a pane that scrolls when it does not fit. A part that fits may draw past its edges, such as the outline of the focus.</summary>
public class OverflowScroll : ScrollViewer
{
    protected override Type StyleKeyOverride => typeof( ScrollViewer );

    protected override Size MeasureOverride( Size availableSize )
    {
        var size = base.MeasureOverride( availableSize );
        if ( Presenter is { } presenter && Content is Control content )
        {
            presenter.ClipToBounds = content.DesiredSize.Height > availableSize.Height;
        }

        return size;
    }
}
