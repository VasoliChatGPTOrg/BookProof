using Avalonia.Automation;
using Avalonia.Input;

namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>
/// Lays out source panes as star-sized columns with keyboard and mouse dividers. It adapts minimum widths to the space
/// available, reports widths the user sets and balances every column on Home or double-click.
/// </summary>
public sealed class SourceColumnLayout : IDisposable
{
    /// <summary>A source column may shrink to this share of an even split before its preferred minimum applies.</summary>
    private const double MinimumShare = .6;

    private const int KeyboardResizeStep = 24;

    private readonly List<ColumnDefinition> _columns = [];
    private readonly Action<IReadOnlyList<double>> _weightsChanged;
    private readonly double _dividerWidth, _minimumWidth, _preferredMinimum;
    private readonly SuppressionScope _balancing = new();

    public Grid Grid { get; } = new()
    {
        Classes = { StudioClasses.Markers.SourceColumns }
    };

    /// <param name="panes">The columns' content, from left to right.</param>
    /// <param name="weights">Each column's share of the width, in the order of the panes.</param>
    /// <param name="names">Column names that label the dividers between neighbors.</param>
    /// <param name="weightsChanged">Receives normalized weights after the user resizes or balances the columns.</param>
    /// <param name="dividerAccessory">Creates a control placed on a divider, above it, given the index of the pane before the divider.</param>
    public SourceColumnLayout( IReadOnlyList<Control> panes, IReadOnlyList<double> weights, IReadOnlyList<string> names, Action<IReadOnlyList<double>> weightsChanged,
        Func<int, Control>? dividerAccessory = null )
    {
        _weightsChanged = weightsChanged;
        _dividerWidth = StudioLayout.Number( "Shell.Divider" );
        _minimumWidth = StudioLayout.Number( "SourcePane.MinimumWidth" );
        _preferredMinimum = StudioLayout.Number( "SourcePane.PreferredMinimumWidth" );
        for ( var i = 0; i < panes.Count; i ++ )
        {
            if ( i > 0 )
            {
                Grid.ColumnDefinitions.Add( new ColumnDefinition( new GridLength( _dividerWidth ) ) );
            }

            var column = new ColumnDefinition( new GridLength( weights[ i ], GridUnitType.Star ) )
            {
                MinWidth = _minimumWidth
            };
            column.PropertyChanged += OnColumnChanged;
            _columns.Add( column );
            Grid.ColumnDefinitions.Add( column );
            Place( Grid, panes[ i ], 0, i * 2 );
        }
        Grid.SizeChanged += ( _, _ ) => AdaptMinimumWidths();
        for ( var i = 1; i < panes.Count; i ++ )
        {
            Place( Grid, Divider( names[ i - 1 ], names[ i ] ), 0, i * 2 - 1 );
            if ( dividerAccessory?.Invoke( i - 1 ) is { } accessory )
            {
                Place( Grid, accessory, 0, i * 2 - 1 );
            }
        }
    }

    public void Balance()
    {
        using ( _balancing.Enter() )
        {
            foreach ( var column in _columns )
            {
                column.Width = new( 1, GridUnitType.Star );
            }
        }
        Remember();
    }

    public void Dispose()
    {
        foreach ( var column in _columns )
        {
            column.PropertyChanged -= OnColumnChanged;
        }
    }

    private GridSplitter Divider( string before, string after )
    {
        var divider = new GridSplitter
        {
            ResizeDirection = GridResizeDirection.Columns,
            ResizeBehavior = GridResizeBehavior.PreviousAndNext,
            Focusable = true,
            KeyboardIncrement = KeyboardResizeStep,
            DragIncrement = 1,
            Classes = { StudioClasses.LinkedDivider }
        };
        AutomationProperties.SetName( divider, ControlsText.Format( DocumentSurfacesText.ResizeAndSourceColumns, before, after ) );
        Explain( divider, DocumentSurfacesText.SourceColumnDividerHelp );
        divider.KeyDown += ( _, e ) =>
        {
            if ( e.Key != Key.Home )
                return;
            Balance();
            e.Handled = true;
        };
        divider.DoubleTapped += ( _, e ) =>
        {
            Balance();
            e.Handled = true;
        };
        return divider;
    }

    /// <summary>Columns keep a usable width but may shrink below the preferred minimum when the window is narrow.</summary>
    private void AdaptMinimumWidths()
    {
        var available = ( Grid.Bounds.Width - _dividerWidth * ( _columns.Count - 1 ) ) / _columns.Count * MinimumShare;
        foreach ( var column in _columns )
        {
            column.MinWidth = Math.Min( _preferredMinimum, Math.Max( _minimumWidth, available ) );
        }
    }

    private void OnColumnChanged( object? sender, AvaloniaPropertyChangedEventArgs args )
    {
        if ( args.Property == ColumnDefinition.WidthProperty )
        {
            Remember();
        }
    }

    private void Remember()
    {
        if ( _balancing.Suppressed || _columns.Count < 2 || _columns.Any( column => !column.Width.IsStar ) )
            return;
        var sum = _columns.Sum( column => column.Width.Value );
        if ( sum > 0 )
        {
            _weightsChanged( [ .. _columns.Select( column => column.Width.Value / sum ) ] );
        }
    }
}
