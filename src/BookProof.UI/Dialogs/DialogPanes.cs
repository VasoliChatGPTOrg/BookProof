namespace Vipl.BookProof.UI.Dialogs;

/// <summary>
/// The panes of a dialog, each under its heading, side by side in the columns that a layout metric names. A dialog that is too narrow for them shows
/// them one under the other (#573).
/// </summary>
public sealed partial class DialogPanes : Grid
{
    private readonly ( Control? Heading, Control Pane )[] _panes;
    private readonly string _columns;
    private readonly bool _ownHeights;
    private bool? _stacked;

    protected override Type StyleKeyOverride => typeof( Grid );

    /// <summary>The width below which the panes stand under each other, from the layout metrics.</summary>
    [ StyledProperty ]
    public partial double StackBelow { get; set; }

    /// <summary>The height of a list among stacked panes, from the layout metrics.</summary>
    [ StyledProperty ]
    public partial double StackedHeight { get; set; }

    /// <param name="columns">The layout metric that names the widths of the columns.</param>
    /// <param name="ownHeights">Whether the panes limit their own lists, so that they can be asked for their full height.</param>
    /// <param name="panes">The panes with their headings, the lists first and the fields last.</param>
    public DialogPanes( string columns, bool ownHeights, params ( Control? Heading, Control Pane )[] panes )
    {
        _columns = columns;
        _ownHeights = ownHeights;
        _panes = panes;
        foreach ( var ( heading, pane ) in panes )
        {
            if ( heading is not null )
            {
                Children.Add( heading );
            }

            Children.Add( pane );
        }

        Bind( StackBelowProperty, this.GetResourceObservable( "Studio.Layout.Dialog.StackPanesBelow" ) );
        Bind( StackedHeightProperty, this.GetResourceObservable( "Studio.Layout.Dialog.StackedPaneHeight" ) );
        Arrange( false );
    }

    /// <summary>Whether the height at this width follows from the panes. Otherwise a list among them fills whatever height it gets.</summary>
    internal bool HasOwnHeight( double width ) => _ownHeights || Stacks( width );

    private bool Stacks( double width ) => width < StackBelow;

    protected override Size MeasureOverride( Size constraint )
    {
        Arrange( Stacks( constraint.Width ) );
        return base.MeasureOverride( constraint );
    }

    private void Arrange( bool stacked )
    {
        if ( _stacked == stacked )
            return;
        _stacked = stacked;
        ColumnDefinitions = stacked ? new( "*" ) : StudioLayout.Columns( _columns );
        RowDefinitions.Clear();
        if ( !stacked )
        {
            RowDefinitions.AddRange( [ new( GridLength.Auto ), new( GridLength.Star ) ] );
        }

        for ( var index = 0; index < _panes.Length; index ++ )
        {
            var ( heading, pane ) = _panes[ index ];
            var row = stacked ? index * 2 : 0;
            if ( stacked )
            {
                // The lists come first and scroll in a height of their own. The last pane holds the fields and takes the height that they need.
                var listed = !_ownHeights && index < _panes.Length - 1;
                RowDefinitions.AddRange( [ new( GridLength.Auto ), new( listed ? new( StackedHeight ) : GridLength.Auto ) ] );
            }

            if ( heading is not null )
            {
                Place( heading, row, stacked ? 0 : index );
            }

            Place( pane, row + 1, stacked ? 0 : index );
        }

        return;

        static void Place( Control control, int row, int column )
        {
            SetRow( control, row );
            SetColumn( control, column );
        }
    }
}
