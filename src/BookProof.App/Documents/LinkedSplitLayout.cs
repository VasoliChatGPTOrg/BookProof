using Avalonia.Automation;
using Avalonia.Input;

namespace BookProof.App.Documents;

/// <summary>
/// Two linked panes side by side or stacked, with a keyboard and mouse divider. It adapts minimum sizes to the space
/// available, reports the split ratio the user sets and balances the panes on Home or double-click.
/// </summary>
internal sealed class LinkedSplitLayout : IDisposable
{
    private const int KeyboardResizeStep = 16;
    private const double BalancedRatio = .5;

    private readonly bool _stacked;
    private readonly AvaloniaObject _first, _last;
    private readonly Action<double> _ratioChanged;

    internal Grid Grid { get; } = new()
    {
        Classes = { "studio-linked-split" }
    };

    internal LinkedSplitLayout( bool stacked, double ratio, Control firstPane, Control lastPane, Action<double> ratioChanged )
    {
        _stacked = stacked;
        _ratioChanged = ratioChanged;
        var dividerWidth = StudioLayout.Number( "Shell.Divider" );
        if ( stacked )
        {
            var minimumHeight = StudioLayout.Number( "SourcePane.MinimumStackedHeight" );
            var first = new RowDefinition( new GridLength( ratio, GridUnitType.Star ) )
            {
                MinHeight = minimumHeight
            };
            var last = new RowDefinition( new GridLength( 1 - ratio, GridUnitType.Star ) )
            {
                MinHeight = minimumHeight
            };
            Grid.RowDefinitions.AddRange( [ first, new RowDefinition( new GridLength( dividerWidth ) ), last ] );
            Grid.SizeChanged += ( _, _ ) => first.MinHeight = last.MinHeight = Math.Max( minimumHeight, ( Grid.Bounds.Height - dividerWidth ) * DocumentViewState.MinimumSplitRatio );
            ( _first, _last ) = ( first, last );
        }
        else
        {
            var minimumWidth = StudioLayout.Number( "SourcePane.MinimumWidth" );
            var first = new ColumnDefinition( new GridLength( ratio, GridUnitType.Star ) )
            {
                MinWidth = minimumWidth
            };
            var last = new ColumnDefinition( new GridLength( 1 - ratio, GridUnitType.Star ) )
            {
                MinWidth = minimumWidth
            };
            Grid.ColumnDefinitions.AddRange( [ first, new ColumnDefinition( new GridLength( dividerWidth ) ), last ] );
            Grid.SizeChanged += ( _, _ ) => first.MinWidth = last.MinWidth = Math.Max( minimumWidth, ( Grid.Bounds.Width - dividerWidth ) * DocumentViewState.MinimumSplitRatio );
            ( _first, _last ) = ( first, last );
        }
        _first.PropertyChanged += Remember;
        _last.PropertyChanged += Remember;
        Place( Grid, firstPane, 0, 0 );
        Place( Grid, Divider(), stacked ? 1 : 0, stacked ? 0 : 1 );
        Place( Grid, lastPane, stacked ? 2 : 0, stacked ? 0 : 2 );
    }

    public void Dispose()
    {
        _first.PropertyChanged -= Remember;
        _last.PropertyChanged -= Remember;
    }

    private GridSplitter Divider()
    {
        var divider = new GridSplitter
        {
            ResizeDirection = _stacked ? GridResizeDirection.Rows : GridResizeDirection.Columns,
            ResizeBehavior = GridResizeBehavior.PreviousAndNext,
            Focusable = true,
            KeyboardIncrement = KeyboardResizeStep,
            DragIncrement = 1,
            Classes = { "studio-linked-divider" }
        };
        AutomationProperties.SetName( divider, UiText.ResizeCodeAndDesignPanes );
        Explain( divider, _stacked ? UiText.ResizeStackedPanesHelp : UiText.ResizeSideBySidePanesHelp );
        divider.DoubleTapped += ( _, e ) =>
        {
            Balance();
            e.Handled = true;
        };
        divider.KeyDown += ( _, e ) =>
        {
            if ( e.Key == Key.Home )
            {
                Balance();
                e.Handled = true;
            }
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
        if ( args.Property != ( _stacked ? RowDefinition.HeightProperty : ColumnDefinition.WidthProperty ) )
            return;
        var first = Length( _first );
        var last = Length( _last );
        var total = first.Value + last.Value;
        if ( first.IsStar && last.IsStar && total > 0 )
        {
            _ratioChanged( first.Value / total );
        }
    }

    private GridLength Length( AvaloniaObject definition ) => _stacked ? ( ( RowDefinition ) definition ).Height : ( ( ColumnDefinition ) definition ).Width;

    private void SetLength( AvaloniaObject definition, double value )
    {
        if ( _stacked )
        {
            ( ( RowDefinition ) definition ).Height = new( value, GridUnitType.Star );
        }
        else
        {
            ( ( ColumnDefinition ) definition ).Width = new( value, GridUnitType.Star );
        }
    }
}
