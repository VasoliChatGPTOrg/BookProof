using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Automation;
using Vipl.BookProof.App.Shell.Geometry;

namespace Vipl.BookProof.App.Shell.Ribbon;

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
    protected override Type StyleKeyOverride => typeof( Border );

    private readonly Grid _full;
    private readonly Button _button;
    private readonly Flyout _flyout = new()
    {
        Placement = PlacementMode.BottomEdgeAlignedLeft
    };
    private readonly TextBlock _shortLabel;
    private double _compactWidth;
    private double _fullWidth;

    internal int Priority { get; }
    internal RibbonGroupSize Size { get; private set; }

    internal RibbonGroup( string label, int priority, Control commands )
    {
        Priority = priority;
        AutomationProperties.SetName( this, label );
        Classes.Add( "studio-group" );
        _full = new Grid
        {
            Classes = { "studio-ribbon-content" },
            RowDefinitions = StudioLayout.Rows( "Ribbon.GroupRows" )
        };
        _full.Children.Add( commands );
        var caption = StudioControls.Text( label, "ribbon-group-label" );
        caption.Classes.Add( "studio-muted" );
        caption.HorizontalAlignment = HorizontalAlignment.Center;
        Grid.SetRow( caption, 1 );
        _full.Children.Add( caption );
        Child = _full;

        // A collapsed group keeps its whole caption: it wraps onto a second line instead of ending in an ellipsis.
        _shortLabel = StudioControls.Text( label );
        _shortLabel.TextWrapping = TextWrapping.Wrap;
        _shortLabel.TextAlignment = TextAlignment.Center;
        _shortLabel.MaxLines = CollapsedCaptionLines;
        _button = new Button
        {
            Content = new StackPanel
            {
                Children = { StudioControls.Glyph( "chevron-down" ), _shortLabel }
            },
            Classes = { "studio-ribbon-group-trigger" }
        };
        _button.Flyout = _flyout;
        AutomationProperties.SetName( _button, label );
        ToolTip.SetTip( _button, label );
        _flyout.Opening += ( _, _ ) =>
        {
            _full.Classes.Remove( "studio-ribbon-compact" );
            _flyout.Content = _full;
        };
        _flyout.Closed += ( _, _ ) =>
        {
            _flyout.Content = null;
            if ( Size != RibbonGroupSize.Collapsed )
            {
                _full.Classes.Set( "studio-ribbon-compact", Size == RibbonGroupSize.Compact );
                Child = _full;
            }
        };
    }

    private const int CollapsedCaptionLines = 2;

    /// <summary>The trigger's own padding and border around the caption, so that no word has to break inside itself.</summary>
    private const double CollapsedCaptionInset = 20;

    private double _collapsedCaptionWidth;

    private double CollapsedCaptionWidth()
    {
        if ( _collapsedCaptionWidth > 0 )
            return _collapsedCaptionWidth;
        var caption = _shortLabel.Text ?? "";
        var probe = StudioControls.Text( caption );
        double Measured( string text )
        {
            probe.Text = text;
            probe.Measure( Avalonia.Size.Infinity );
            return probe.DesiredSize.Width;
        }

        var longestWord = caption.Split( ' ', StringSplitOptions.RemoveEmptyEntries ).Select( Measured ).DefaultIfEmpty( 0 ).Max();
        var whole = Measured( caption );
        return _collapsedCaptionWidth = Math.Ceiling( Math.Max( longestWord, whole / CollapsedCaptionLines ) + CollapsedCaptionInset );
    }

    private double MeasureCommands()
    {
        _full.Measure( Avalonia.Size.Infinity );
        return Math.Ceiling( _full.DesiredSize.Width + Padding.Left + Padding.Right + BorderThickness.Right );
    }

    internal double FullWidth
    {
        get
        {
            if ( Size == RibbonGroupSize.Full || _fullWidth <= 0 )
            {
                var width = MeasureCommands();
                if ( !LayoutValue.Unchanged( _fullWidth, width ) )
                {
                    _fullWidth = width;
                    _compactWidth = 0;
                }
            }
            return _fullWidth;
        }
    }

    internal double WidthFor( RibbonGroupSize size )
    {
        if ( size == RibbonGroupSize.Full )
            return FullWidth;
        if ( size == RibbonGroupSize.Collapsed )
            return Math.Min( FullWidth, Math.Max( StudioLayout.Number( "Ribbon.CollapsedGroupWidth", this ), CollapsedCaptionWidth() ) );
        if ( _compactWidth > 0 )
            return _compactWidth;
        _full.Classes.Add( "studio-ribbon-compact" );
        _compactWidth = MeasureCommands();
        _full.Classes.Set( "studio-ribbon-compact", Size == RibbonGroupSize.Compact );
        return _compactWidth;
    }

    internal void Show( RibbonGroupSize size )
    {
        if ( size == Size )
            return;
        Size = size;
        if ( _flyout.IsOpen )
        {
            _flyout.Hide();
        }
        _full.Classes.Set( "studio-ribbon-compact", size == RibbonGroupSize.Compact );
        Child = size == RibbonGroupSize.Collapsed || _flyout.IsOpen ? _button : _full;
    }
}
