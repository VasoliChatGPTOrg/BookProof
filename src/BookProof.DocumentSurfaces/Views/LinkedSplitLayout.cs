using Avalonia.Automation;
using Avalonia.Input;

namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>
/// Code and Design of a document or two views of it, side by side or stacked, with a keyboard and mouse divider. It adapts minimum sizes to the space
/// available, reports the split ratio the user sets and balances the panes on Home or double-click.
/// </summary>
public sealed class LinkedSplitLayout : IDisposable
{
    private const int KeyboardResizeStep = 16;
    private const double BalancedRatio = .5;

    private readonly bool _stacked;
    private readonly AvaloniaObject _first, _last;
    private readonly Action<double> _ratioChanged;
    private readonly StyledProperty<GridLength> _lengthProperty;
    private readonly StyledProperty<double> _minimumProperty;
    private readonly double _minimumSize, _dividerWidth;

    public Grid Grid { get; } = new();

    /// <summary>
    /// Two panes with a divider between them. The marker is the class that tells the grid of this split from another one inside it, and the caption says what the divider resizes, which is Code and Design
    /// unless it is given.
    /// </summary>
    public LinkedSplitLayout( bool stacked, double ratio, Control firstPane, Control lastPane, Action<double> ratioChanged,
        string marker = StudioClasses.Markers.LinkedSplit, string? caption = null )
    {
        Grid.Classes.Add( marker );
        _stacked = stacked;
        _ratioChanged = ratioChanged;
        _lengthProperty = stacked ? RowDefinition.HeightProperty : ColumnDefinition.WidthProperty;
        _minimumProperty = stacked ? RowDefinition.MinHeightProperty : ColumnDefinition.MinWidthProperty;
        _minimumSize = StudioLayout.Number( stacked ? "SourcePane.MinimumStackedHeight" : "SourcePane.MinimumWidth" );
        _dividerWidth = StudioLayout.Number( "Shell.Divider" );
        ( _first, _last ) = stacked
            ? CreateAxis<RowDefinition>( ratio, Grid.RowDefinitions.AddRange )
            : CreateAxis<ColumnDefinition>( ratio, Grid.ColumnDefinitions.AddRange );
        Grid.SizeChanged += Resize;
        _first.PropertyChanged += Remember;
        _last.PropertyChanged += Remember;
        Place( Grid, firstPane, 0 );
        Place( Grid, Divider( caption ?? DocumentSurfacesText.ResizeCodeAndDesignPanes ), stacked ? 1 : 0, stacked ? 0 : 1 );
        Place( Grid, lastPane, stacked ? 2 : 0, stacked ? 0 : 2 );
    }

    public void Dispose()
    {
        Grid.SizeChanged -= Resize;
        _first.PropertyChanged -= Remember;
        _last.PropertyChanged -= Remember;
    }

    private ( AvaloniaObject First, AvaloniaObject Last ) CreateAxis<TDefinition>( double ratio, Action<IEnumerable<TDefinition>> add )
        where TDefinition : AvaloniaObject, new()
    {
        var first = Definition( ratio );
        var last = Definition( 1 - ratio );
        first.SetValue( _minimumProperty, _minimumSize );
        last.SetValue( _minimumProperty, _minimumSize );
        add( [ first, Definition( _dividerWidth, GridUnitType.Pixel ), last ] );
        return ( first, last );

        TDefinition Definition( double value, GridUnitType unit = GridUnitType.Star )
        {
            var definition = new TDefinition();
            definition.SetValue( _lengthProperty, new( value, unit ) );
            return definition;
        }
    }

    private void Resize( object? sender, SizeChangedEventArgs args )
    {
        var available = _stacked ? Grid.Bounds.Height : Grid.Bounds.Width;
        var minimum = Math.Max( _minimumSize, ( available - _dividerWidth ) * DocumentViewState.MinimumSplitRatio );
        _first.SetValue( _minimumProperty, minimum );
        _last.SetValue( _minimumProperty, minimum );
    }

    private GridSplitter Divider( string caption )
    {
        var divider = new GridSplitter
        {
            ResizeDirection = _stacked ? GridResizeDirection.Rows : GridResizeDirection.Columns,
            ResizeBehavior = GridResizeBehavior.PreviousAndNext,
            Focusable = true,
            KeyboardIncrement = KeyboardResizeStep,
            DragIncrement = 1,
            Classes = { StudioClasses.LinkedDivider }
        };
        AutomationProperties.SetName( divider, caption );
        Explain( divider, _stacked ? DocumentSurfacesText.ResizeStackedPanesHelp : DocumentSurfacesText.ResizeSideBySidePanesHelp );
        divider.DoubleTapped += ( _, e ) =>
        {
            Balance();
            e.Handled = true;
        };
        divider.KeyDown += ( _, e ) =>
        {
            if ( e.Key != Key.Home )
                return;
            Balance();
            e.Handled = true;
        };
        return divider;
    }

    private void Balance()
    {
        SetLength( _first, BalancedRatio );
        SetLength( _last, BalancedRatio );
        _ratioChanged( BalancedRatio );
    }

    private void Remember( object? sender, AvaloniaPropertyChangedEventArgs args )
    {
        if ( args.Property != _lengthProperty )
            return;
        var first = Length( _first );
        var last = Length( _last );
        var total = first.Value + last.Value;
        if ( first.IsStar && last.IsStar && total > 0 )
        {
            _ratioChanged( first.Value / total );
        }
    }

    private GridLength Length( AvaloniaObject definition ) => definition.GetValue( _lengthProperty );

    private void SetLength( AvaloniaObject definition, double value ) => definition.SetValue( _lengthProperty, new( value, GridUnitType.Star ) );
}
