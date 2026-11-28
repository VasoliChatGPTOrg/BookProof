using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Automation;

namespace BookProof.App.Shell.Ribbon;

internal enum RibbonGroupSize
{
    Full, Compact, Collapsed
}

/// <summary>Measures the real groups and reduces the least important ones first. Each popup hosts the original controls.</summary>
internal sealed class RibbonStrip : Panel
{
    protected override Size MeasureOverride( Size availableSize )
    {
        var groups = Children.OfType<RibbonGroup>().ToArray();
        var gap = StudioLayout.Number( "Ribbon.GroupGap", this );
        var total = gap * Math.Max( 0, groups.Length - 1 ) + groups.Sum( group => group.FullWidth );
        var sizes = new RibbonGroupSize[ groups.Length ];
        var order = Enumerable.Range( 0, groups.Length ).OrderByDescending( i => groups[ i ].Priority ).ThenByDescending( i => i ).ToArray();
        foreach ( var size in new[] { RibbonGroupSize.Compact, RibbonGroupSize.Collapsed } )
        {
            foreach ( var index in order )
            {
                if ( total <= availableSize.Width )
                    break;
                var group = groups[ index ];
                var saving = group.WidthFor( sizes[ index ] ) - group.WidthFor( size );
                if ( saving <= 0 )
                    continue;
                sizes[ index ] = size;
                total -= saving;
            }
        }

        for ( var i = 0; i < groups.Length; i ++ )
        {
            groups[ i ].Show( sizes[ i ] );
            groups[ i ].Measure( new( groups[ i ].WidthFor( sizes[ i ] ), availableSize.Height ) );
        }
        return new( Math.Min( availableSize.Width, total ), StudioLayout.Number( "Ribbon.CommandHeight", this ) );
    }

    protected override Size ArrangeOverride( Size finalSize )
    {
        var x = 0d;
        var gap = StudioLayout.Number( "Ribbon.GroupGap", this );
        foreach ( var group in Children.OfType<RibbonGroup>() )
        {
            var width = group.WidthFor( group.Size );
            group.Arrange( new( x, 0, width, finalSize.Height ) );
            x += width + gap;
        }
        return finalSize;
    }
}

internal sealed class RibbonGroup : Border
{
    private readonly Grid _full;
    private readonly Button _button;
    private readonly Flyout _flyout = new()
    {
        Placement = PlacementMode.BottomEdgeAlignedLeft
    };
    private readonly TextBlock _shortLabel;
    private readonly string _label;
    private double _fullWidth;

    internal int Priority { get; }
    internal RibbonGroupSize Size { get; private set; }

    internal RibbonGroup( string label, int priority, Control commands )
    {
        Priority = priority;
        _label = label;
        Classes.Add( "studio-group" );
        _full = new Grid
        {
            RowDefinitions = StudioLayout.Rows( "Ribbon.GroupRows" )
        };
        _full.Children.Add( commands );
        var caption = StudioControls.Text( label, "ribbon-group-label" );
        caption.Classes.Add( "studio-muted" );
        caption.HorizontalAlignment = HorizontalAlignment.Center;
        Grid.SetRow( caption, 1 );
        _full.Children.Add( caption );
        Child = _full;

        _shortLabel = StudioControls.ChromeText( label );
        _button = new Button
        {
            Content = new StackPanel
            {
                Children = { StudioControls.Glyph( "chevron-down" ), _shortLabel }
            },
            Classes = { "studio-ribbon-group-trigger" }
        };
        AutomationProperties.SetName( _button, label );
        ToolTip.SetTip( _button, label );
        _button.Click += ( _, _ ) =>
        {
            _flyout.Content = _full;
            _flyout.ShowAt( _button );
        };
        _flyout.Closed += ( _, _ ) =>
        {
            _flyout.Content = null;
            if ( Size == RibbonGroupSize.Full )
            {
                Child = _full;
            }
        };
    }

    internal double FullWidth
    {
        get
        {
            if ( Size == RibbonGroupSize.Full || _fullWidth == 0 )
            {
                _full.Measure( Avalonia.Size.Infinity );
                _fullWidth = Math.Ceiling( _full.DesiredSize.Width + Padding.Left + Padding.Right + BorderThickness.Right );
            }
            return _fullWidth;
        }
    }

    internal double WidthFor( RibbonGroupSize size ) => size switch
    {
        RibbonGroupSize.Full => FullWidth,
        RibbonGroupSize.Compact => Math.Min( FullWidth, StudioLayout.Number( "Ribbon.CompactGroupWidth", this ) ),
        _ => Math.Min( FullWidth, StudioLayout.Number( "Ribbon.CollapsedGroupWidth", this ) )
    };

    internal void Show( RibbonGroupSize size )
    {
        if ( size == Size )
            return;
        Size = size;
        if ( _flyout.IsOpen )
        {
            _flyout.Hide();
        }
        _shortLabel.Text = size == RibbonGroupSize.Collapsed ? null : _label;
        Child = size == RibbonGroupSize.Full && !_flyout.IsOpen ? _full : _button;
    }
}
