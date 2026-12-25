namespace Vipl.BookProof.UI.Dialogs;

/// <summary>How high the panes of a <see cref="DialogPanes"/> are when they stand under each other.</summary>
public enum StackedPanes
{
    /// <summary>The panes before the last one are lists that scroll in a height of their own; the last one holds fields and takes the height they need.</summary>
    ListsThenFields,

    /// <summary>Every pane is a list or a text that scrolls in a height of its own.</summary>
    Lists,

    /// <summary>Every pane takes the height that it needs.</summary>
    FullHeight,

    /// <summary>The panes limit their own lists, so side by side they can be asked for their full height too.</summary>
    OwnHeights
}

/// <summary>
/// The panes of a dialog, each under its heading, side by side in the columns that a layout metric names. A dialog that is too narrow for them shows
/// them one under the other (#573).
/// </summary>
public sealed partial class DialogPanes : Grid
{
    private readonly ( Control? Heading, Control Pane )[] _panes;
    private readonly string _columns;
    private readonly StackedPanes _heights;
    private bool? _stacked;

    protected override Type StyleKeyOverride => typeof( Grid );

    /// <summary>The width below which the panes stand under each other, from the layout metrics.</summary>
    [ StyledProperty ]
    public partial double StackBelow { get; set; }

    /// <summary>The height of a list among stacked panes, from the layout metrics.</summary>
    [ StyledProperty ]
    public partial double StackedHeight { get; set; }

    /// <param name="columns">The layout metric that names the widths of the columns.</param>
    /// <param name="heights">The heights of stacked panes.</param>
    /// <param name="panes">The panes with their headings, the lists first and the fields last.</param>
    public DialogPanes( string columns, StackedPanes heights, params ( Control? Heading, Control Pane )[] panes )
    {
        _columns = columns;
        _heights = heights;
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
    internal bool HasOwnHeight( double width ) => _heights == StackedPanes.OwnHeights || Stacks( width );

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
        // Panes without headings have no row for them, or the space between the rows would push them down.
        var headed = _panes.Any( pane => pane.Heading is not null );
        var rows = headed ? 2 : 1;
        if ( !stacked )
        {
            if ( headed )
            {
                RowDefinitions.Add( new( GridLength.Auto ) );
            }

            RowDefinitions.Add( new( GridLength.Star ) );
        }

        for ( var index = 0; index < _panes.Length; index ++ )
        {
            var ( heading, pane ) = _panes[ index ];
            var row = stacked ? index * rows : 0;
            if ( stacked )
            {
                var listed = _heights == StackedPanes.Lists || _heights == StackedPanes.ListsThenFields && index < _panes.Length - 1;
                if ( headed )
                {
                    RowDefinitions.Add( new( GridLength.Auto ) );
                }

                RowDefinitions.Add( new( listed ? new( StackedHeight ) : GridLength.Auto ) );
            }

            if ( heading is not null )
            {
                Place( heading, row, stacked ? 0 : index );
            }

            Place( pane, row + rows - 1, stacked ? 0 : index );
        }

        return;

        static void Place( Control control, int row, int column )
        {
            SetRow( control, row );
            SetColumn( control, column );
        }
    }
}
