using Avalonia.Automation;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Vipl.BookProof.App.Shell.Geometry;

namespace Vipl.BookProof.App.Shell.Ribbon;

internal enum RibbonGroupSize
{
    Full, Compact, Collapsed
}

/// <summary>
/// Measures the real groups and reduces the least important ones first: full, compact, collapsed and finally overflow,
/// where groups that still do not fit open from one More groups button. Each popup hosts the original controls.
/// </summary>
internal sealed class RibbonStrip : Panel
{
    /// <summary>The groups that the current width moves into More groups, in their ribbon order.</summary>
    internal IReadOnlyList<RibbonGroup> OverflowGroups { get; private set; } = [];

    /// <summary>The More groups button once a width has needed it; hidden while every group fits.</summary>
    internal Button? OverflowButton { get; private set; }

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

        total = MoveIntoOverflow( groups, sizes, order, total, gap, availableSize );
        for ( var i = 0; i < groups.Length; i ++ )
        {
            groups[ i ].Show( sizes[ i ] );
            groups[ i ].Measure( new( groups[ i ].WidthFor( sizes[ i ] ), availableSize.Height ) );
        }
        return new( Math.Min( availableSize.Width, total ), StudioLayout.Number( "Ribbon.CommandHeight", this ) );
    }

    /// <summary>
    /// Issue #573: a phone is narrower than the collapsed groups of a tab, so the least important groups leave the strip
    /// for one More groups button instead of running past the view's edge.
    /// </summary>
    private double MoveIntoOverflow( RibbonGroup[] groups, RibbonGroupSize[] sizes, int[] order, double total, double gap, Size availableSize )
    {
        var hidden = new bool[ groups.Length ];
        if ( total > availableSize.Width )
        {
            var overflow = Overflow();
            overflow.Measure( Size.Infinity );
            total += overflow.DesiredSize.Width + gap;
            foreach ( var index in order )
            {
                if ( total <= availableSize.Width || hidden.Count( moved => !moved ) == 1 )
                    break;
                hidden[ index ] = true;
                total -= groups[ index ].WidthFor( sizes[ index ] ) + gap;
                sizes[ index ] = RibbonGroupSize.Collapsed;
            }
        }

        for ( var i = 0; i < groups.Length; i ++ )
        {
            groups[ i ].IsVisible = !hidden[ i ];
        }
        OverflowGroups = [ .. groups.Where( ( _, index ) => hidden[ index ] ) ];
        if ( OverflowButton is { } shown )
        {
            shown.IsVisible = OverflowGroups.Count > 0;
            shown.Measure( new( shown.IsVisible ? double.PositiveInfinity : 0, availableSize.Height ) );
        }
        return total;
    }

    private Button Overflow()
    {
        if ( OverflowButton is { } existing )
            return existing;
        var menu = new MenuFlyout
        {
            Placement = PlacementMode.BottomEdgeAlignedRight
        };
        var button = OverflowButton = new Button
        {
            Content = new StackPanel
            {
                Children = { Glyph( "chevron-down" ), Text( UiText.MoreRibbonGroups ) }
            },
            Classes = { StudioClasses.RibbonGroupTrigger },
            Flyout = menu
        };
        AutomationProperties.SetName( button, UiText.MoreRibbonGroups );
        ToolTip.SetTip( button, UiText.MoreRibbonGroups );
        menu.Opening += ( _, _ ) =>
        {
            menu.Items.Clear();
            foreach ( var group in OverflowGroups )
            {
                var item = new MenuItem
                {
                    Header = group.Label
                };
                item.Click += ( _, _ ) => group.OpenAt( button );
                menu.Items.Add( item );
            }
        };
        Children.Add( button );
        return button;
    }

    /// <summary>Measures every group anew with the view's current layout metrics (#573).</summary>
    internal void RefreshMetrics()
    {
        foreach ( var group in Children.OfType<RibbonGroup>() )
        {
            group.RefreshMetrics();
        }
        InvalidateMeasure();
    }

    protected override Size ArrangeOverride( Size finalSize )
    {
        var x = 0d;
        var gap = StudioLayout.Number( "Ribbon.GroupGap", this );
        foreach ( var group in Children.OfType<RibbonGroup>().Where( group => group.IsVisible ) )
        {
            var width = group.WidthFor( group.Size );
            group.Arrange( new( x, 0, width, finalSize.Height ) );
            x += width + gap;
        }

        if ( OverflowButton is { IsVisible: true } overflow )
        {
            overflow.Arrange( new( x, 0, overflow.DesiredSize.Width, finalSize.Height ) );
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

    /// <summary>The group rows of the layout metrics that the commands were last laid out with (#573).</summary>
    private string _rows;

    /// <summary>Whether the cached widths were measured with metrics that the view has since replaced.</summary>
    private bool _metricsChanged;

    internal int Priority { get; }
    internal RibbonGroupSize Size { get; private set; }
    internal string Label { get; }

    internal RibbonGroup( string label, int priority, Control commands )
    {
        Priority = priority;
        Label = label;
        AutomationProperties.SetName( this, label );
        Classes.Add( StudioClasses.Group );
        _rows = StudioLayout.Metric<string>( "Ribbon.GroupRows" );
        _full = new Grid
        {
            Classes = { StudioClasses.RibbonContent },
            RowDefinitions = new( _rows )
        };
        _full.Children.Add( commands );
        var caption = Text( label, StudioClasses.RibbonGroupLabel );
        caption.Classes.Add( StudioClasses.Muted );
        caption.HorizontalAlignment = HorizontalAlignment.Center;
        Grid.SetRow( caption, 1 );
        _full.Children.Add( caption );
        Child = _full;

        // A collapsed group keeps its whole caption: it wraps onto a second line instead of ending in an ellipsis.
        _shortLabel = Text( label );
        _shortLabel.TextWrapping = TextWrapping.Wrap;
        _shortLabel.TextAlignment = TextAlignment.Center;
        _shortLabel.MaxLines = CollapsedCaptionLines;
        _button = new Button
        {
            Content = new StackPanel
            {
                Children = { Glyph( "chevron-down" ), _shortLabel }
            },
            Classes = { StudioClasses.RibbonGroupTrigger },
            Flyout = _flyout
        };
        AutomationProperties.SetName( _button, label );
        ToolTip.SetTip( _button, label );
        _flyout.Opening += ( _, _ ) =>
        {
            _full.Classes.Remove( StudioClasses.RibbonCompact );
            _flyout.Content = _full;
        };
        _flyout.Closed += ( _, _ ) =>
        {
            _flyout.Content = null;
            if ( Size == RibbonGroupSize.Collapsed )
                return;
            _full.Classes.Set( StudioClasses.RibbonCompact, Size == RibbonGroupSize.Compact );
            Child = _full;
        };
    }

    /// <summary>
    /// Issue #573: the touch layouts give the view its own group rows, which a group can read only once it is in the
    /// view.
    /// </summary>
    protected override void OnAttachedToLogicalTree( LogicalTreeAttachmentEventArgs e )
    {
        base.OnAttachedToLogicalTree( e );
        var rows = StudioLayout.Metric<string>( "Ribbon.GroupRows", this );
        if ( rows != _rows )
        {
            RefreshMetrics();
        }
    }

    /// <summary>Reads the group rows again and measures the commands anew, after the view replaced its layout metrics.</summary>
    internal void RefreshMetrics()
    {
        _rows = StudioLayout.Metric<string>( "Ribbon.GroupRows", this );
        _full.RowDefinitions = new( _rows );
        _metricsChanged = true;
        _compactWidth = 0;
        _collapsedCaptionWidth = 0;
        ( Parent as Layoutable )?.InvalidateMeasure();
    }

    /// <summary>Opens the group's commands below another control, as More groups does for a group it holds.</summary>
    internal void OpenAt( Control target ) => _flyout.ShowAt( target );

    /// <summary>Whether the group's commands are open in their popup.</summary>
    internal bool CommandsOpen => _flyout.IsOpen;

    private const int CollapsedCaptionLines = 2;

    /// <summary>The trigger's own padding and border around the caption, so that no word has to break inside itself.</summary>
    private const double CollapsedCaptionInset = 20;

    private double _collapsedCaptionWidth;

    private double CollapsedCaptionWidth()
    {
        if ( _collapsedCaptionWidth > 0 )
            return _collapsedCaptionWidth;
        var caption = _shortLabel.Text ?? "";
        var probe = Text( caption );

        var longestWord = caption.Split( ' ', StringSplitOptions.RemoveEmptyEntries ).Select( Measured ).DefaultIfEmpty( 0 ).Max();
        var whole = Measured( caption );
        return _collapsedCaptionWidth = Math.Ceiling( Math.Max( longestWord, whole / CollapsedCaptionLines ) + CollapsedCaptionInset );

        double Measured( string text )
        {
            probe.Text = text;
            probe.Measure( Avalonia.Size.Infinity );
            return probe.DesiredSize.Width;
        }
    }

    private double MeasureCommands()
    {
        _full.Measure( Avalonia.Size.Infinity );
        return Math.Ceiling( _full.DesiredSize.Width + Padding.Left + Padding.Right + BorderThickness.Right );
    }

    private double MeasureFullCommands()
    {
        _metricsChanged = false;
        _full.Classes.Remove( StudioClasses.RibbonCompact );
        var width = MeasureCommands();
        _full.Classes.Set( StudioClasses.RibbonCompact, Size == RibbonGroupSize.Compact );
        return width;
    }

    internal double FullWidth
    {
        get
        {
            if ( Size != RibbonGroupSize.Full && field > 0 && !_metricsChanged )
                return field;
            var width = _metricsChanged ? MeasureFullCommands() : MeasureCommands();
            if ( LayoutValue.Unchanged( field, width ) )
                return field;
            field = width;
            _compactWidth = 0;
            return field;
        }
    }

    internal double WidthFor( RibbonGroupSize size ) => size switch
    {
        RibbonGroupSize.Full => FullWidth,
        RibbonGroupSize.Collapsed => Math.Min( FullWidth, Math.Max( StudioLayout.Number( "Ribbon.CollapsedGroupWidth", this ), CollapsedCaptionWidth() ) ),
        _ => CompactWidth()
    };

    private double CompactWidth()
    {
        if ( _compactWidth > 0 )
            return _compactWidth;
        _full.Classes.Add( StudioClasses.RibbonCompact );
        _compactWidth = MeasureCommands();
        _full.Classes.Set( StudioClasses.RibbonCompact, Size == RibbonGroupSize.Compact );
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
        _full.Classes.Set( StudioClasses.RibbonCompact, size == RibbonGroupSize.Compact );
        Child = size == RibbonGroupSize.Collapsed || _flyout.IsOpen ? _button : _full;
    }
}
