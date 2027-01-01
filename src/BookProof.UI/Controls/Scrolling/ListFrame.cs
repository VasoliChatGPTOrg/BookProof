namespace Vipl.BookProof.UI.Controls;

/// <summary>
/// A list among the fields of a dialog or a pane. It fills the height that it gets. Where its surroundings scroll and any height would do, the list asks
/// for the height that a layout metric names, so an empty list keeps its place and the fields beside it never lose theirs (#573, #521).
/// </summary>
public sealed partial class ListFrame : Decorator
{
    /// <summary>The height that the list asks for where any height would do, from the layout metrics.</summary>
    [ StyledProperty ]
    public partial double AskedHeight { get; set; }

    static ListFrame()
    {
        AffectsMeasure<ListFrame>( AskedHeightProperty );
    }

    /// <param name="height">The layout metric of <see cref="AskedHeight"/>.</param>
    /// <param name="list">The list, which scrolls by itself.</param>
    public ListFrame( string height, ListBox list )
    {
        Child = list;
        Bind( AskedHeightProperty, this.GetResourceObservable( "Studio.Layout." + height ) );
    }

    protected override Size MeasureOverride( Size availableSize ) => double.IsInfinity( availableSize.Height )
        ? base.MeasureOverride( availableSize.WithHeight( AskedHeight ) ).WithHeight( AskedHeight )
        : base.MeasureOverride( availableSize );
}
