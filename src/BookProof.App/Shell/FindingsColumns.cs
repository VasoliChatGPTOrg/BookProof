namespace Vipl.BookProof.App.Shell;

/// <summary>
/// The severity, category and status cells of one line of the findings table. While its width holds the cells side by side,
/// they stand in their columns, whose widths the layout gives them. A narrower line hides the cells and shows its compact
/// line instead, "Severity · Category · Status" on one line; the header has no compact line, so it hides altogether. Lines
/// without fixed cell widths, outside the Studio styles, always keep their columns.
/// </summary>
internal sealed partial class FindingsColumns : Panel
{
    private readonly Control[] _cells;
    private readonly Control? _compact;

    /// <summary>The gap between two columns.</summary>
    [ StyledProperty ]
    public partial double Spacing { get; set; }

    /// <summary>Whether the line is too narrow for its columns and shows its compact line, or nothing for the header.</summary>
    internal bool IsCompact { get; private set; }

    internal IReadOnlyList<Control> Cells => _cells;

    internal Control? Compact => _compact;

    static FindingsColumns()
    {
        AffectsMeasure<FindingsColumns>( SpacingProperty );
    }

    internal FindingsColumns( Control[] cells, Control? compact )
    {
        _cells = cells;
        _compact = compact;
        Children.AddRange( cells );
        if ( compact is not null )
        {
            compact.IsVisible = false;
            Children.Add( compact );
        }
    }

    /// <summary>The width the cells need side by side, or zero when a cell has no fixed width.</summary>
    private double ColumnsWidth => _cells.Any( cell => double.IsNaN( cell.Width ) ) ? 0 : _cells.Sum( cell => cell.Width ) + Spacing * ( _cells.Length - 1 );

    protected override Size MeasureOverride( Size availableSize )
    {
        ShowCompact( availableSize.Width < ColumnsWidth );
        if ( IsCompact )
        {
            if ( _compact is null )
                return default;
            _compact.Measure( availableSize );
            return _compact.DesiredSize;
        }

        var width = Spacing * ( _cells.Length - 1 );
        var height = 0d;
        foreach ( var cell in _cells )
        {
            cell.Measure( new Size( double.PositiveInfinity, availableSize.Height ) );
            width += cell.DesiredSize.Width;
            height = Math.Max( height, cell.DesiredSize.Height );
        }
        return new Size( width, height );
    }

    protected override Size ArrangeOverride( Size finalSize )
    {
        if ( IsCompact )
        {
            _compact?.Arrange( new Rect( finalSize ) );
            return finalSize;
        }

        var left = 0d;
        foreach ( var cell in _cells )
        {
            cell.Arrange( new Rect( left, 0, cell.DesiredSize.Width, finalSize.Height ) );
            left += cell.DesiredSize.Width + Spacing;
        }
        return finalSize;
    }

    private void ShowCompact( bool compact )
    {
        if ( IsCompact == compact )
            return;
        IsCompact = compact;
        foreach ( var cell in _cells )
        {
            cell.IsVisible = !compact;
        }
        if ( _compact is not null )
        {
            _compact.IsVisible = compact;
        }
    }
}
