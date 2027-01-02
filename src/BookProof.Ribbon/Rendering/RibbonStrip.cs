using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Vipl.BookProof.UI.Controls;
using Vipl.BookProof.UI.Localization;
using Vipl.BookProof.UI.Themes;
using static Vipl.BookProof.UI.Controls.StudioControls;

namespace Vipl.BookProof.Ribbon.Rendering;

/// <summary>
/// Measures the real groups and reduces the least important ones first: full, compact, collapsed and finally overflow,
/// where groups that still do not fit open from one More groups button. Each popup hosts the original controls.
/// </summary>
public sealed class RibbonStrip : Panel
{
    private RibbonGroup[] _waiting = [];

    public RibbonStrip()
    {
    }

    /// <summary>
    /// A strip whose groups join it when its tab is first opened. A control in the window holds an instance of every style rule
    /// for its type, and the tabs that nobody has opened held two thirds of the styles of a phone (#708).
    /// </summary>
    public RibbonStrip( IEnumerable<RibbonGroup> groups ) => _waiting = [ .. groups ];

    /// <summary>The groups in their ribbon order, also while the tab has not been opened yet.</summary>
    public IReadOnlyList<RibbonGroup> Groups => _waiting.Length > 0 ? _waiting : [ .. Children.OfType<RibbonGroup>() ];

    /// <summary>The groups that the current width moves into More groups, in their ribbon order.</summary>
    public IReadOnlyList<RibbonGroup> OverflowGroups { get; private set; } = [];

    /// <summary>The More groups button once a width has needed it; hidden while every group fits.</summary>
    public Button? OverflowButton { get; private set; }

    protected override void OnAttachedToVisualTree( VisualTreeAttachmentEventArgs e )
    {
        base.OnAttachedToVisualTree( e );
        Children.AddRange( _waiting );
        _waiting = [];
    }

    protected override Size MeasureOverride( Size availableSize )
    {
        var groups = Children.OfType<RibbonGroup>().ToArray();
        var gap = StudioLayout.Number( "Ribbon.GroupGap", this );
        var focused = groups.FirstOrDefault( group => group.IsKeyboardFocusWithin );
        var reached = FocusInside( focused ?? ( Control? ) OverflowButton );
        var layout = RibbonLayout.Fit( groups, availableSize.Width, gap, MeasureOverflow );
        for ( var i = 0; i < groups.Length; i ++ )
        {
            var placement = layout.Groups[ i ];
            var group = groups[ i ];
            group.IsVisible = !placement.InOverflow;
            group.Show( placement.Size );
            group.Measure( new( group.WidthFor( placement.Size ), availableSize.Height ) );
        }
        OverflowGroups = [ .. groups.Where( ( _, index ) => layout.Groups[ index ].InOverflow ) ];
        var size = new Size( layout.Width, StudioLayout.Number( "Ribbon.CommandHeight", this ) );
        if ( OverflowButton is not { } shown )
            return size;
        shown.IsVisible = OverflowGroups.Count > 0;
        shown.Measure( new( shown.IsVisible ? double.PositiveInfinity : 0, availableSize.Height ) );
        // The focus follows a group into More groups and back out of it.
        switch ( focused )
        {
            case { IsVisible: false } when reached is { } method:
                shown.Focus( method );
                break;
            case null when reached is { } method && !shown.IsVisible:
                groups.LastOrDefault( group => group.HasStop )?.TakeFocus( method );
                break;
        }

        return size;
    }

    private double MeasureOverflow()
    {
        var button = Overflow();
        // Avalonia measures hidden controls as zero when a previously wide strip narrows again.
        button.IsVisible = true;
        button.Measure( Size.Infinity );
        return button.DesiredSize.Width;
    }

    private Button Overflow()
    {
        if ( OverflowButton is { } existing )
            return existing;
        var menu = ListedMenu( () => OverflowGroups.Select( HiddenGroup ) );
        menu.Placement = PlacementMode.BottomEdgeAlignedRight;
        var button = OverflowButton = new Button
        {
            Content = RibbonGroup.FoldedFace( RibbonGroup.UnnamedIcon, Text( ControlsText.MoreRibbonGroups ) ),
            Classes = { StudioClasses.RibbonGroupTrigger },
            Flyout = menu
        };
        AutomationProperties.SetName( button, ControlsText.MoreRibbonGroups );
        ToolTip.SetTip( button, ControlsText.MoreRibbonGroups );
        Children.Add( button );
        return button;
    }

    private MenuItem HiddenGroup( RibbonGroup group )
    {
        var item = new MenuItem
        {
            Header = group.Label
        };
        item.Click += ( _, _ ) =>
        {
            if ( !group.CommandsOpen )
            {
                group.OpenAt( OverflowButton! );
            }
        };
        return item;
    }

    /// <summary>Measures every group anew with the view's current layout metrics (#573).</summary>
    public void RefreshMetrics()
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

public sealed class RibbonGroup : Border, IRibbonGroupMetrics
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

    public int Priority { get; }
    public RibbonGroupSize Size { get; private set; }
    public string Label { get; }

    /// <summary>The icon of a folded group that does not say what it holds.</summary>
    internal const string UnnamedIcon = "more";

    public RibbonGroup( string label, int priority, Control commands, string icon = UnnamedIcon )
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
        AutomationProperties.SetName( _full, label );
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
            Content = FoldedFace( icon, _shortLabel ),
            Classes = { StudioClasses.RibbonGroupTrigger },
            Flyout = _flyout
        };
        AutomationProperties.SetName( _button, label );
        ToolTip.SetTip( _button, label );
        _flyout.Opening += ( _, _ ) =>
        {
            _full.Classes.Remove( StudioClasses.RibbonCompact );
            // Without a command to focus, the popup would send the focus to the next control of the window, where Escape does not close it.
            _full.Focusable = FirstCommand() is null;
            _flyout.Content = _full;
        };
        _flyout.Closed += ( _, _ ) =>
        {
            _full.Focusable = false;
            _flyout.Content = null;
            if ( Size == RibbonGroupSize.Collapsed )
                return;
            _full.Classes.Set( StudioClasses.RibbonCompact, Size == RibbonGroupSize.Compact );
            Child = _full;
        };
    }

    /// <summary>A folded group looks like a large command, as in V18 (#709): the icon, the caption and an arrow for the commands behind it.</summary>
    internal static StackPanel FoldedFace( string icon, TextBlock caption ) => new()
    {
        Children = { Glyph( icon, "selected" ), caption, Glyph( "chevron-down" ) }
    };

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
    public void RefreshMetrics()
    {
        _rows = StudioLayout.Metric<string>( "Ribbon.GroupRows", this );
        _full.RowDefinitions = new( _rows );
        _metricsChanged = true;
        _compactWidth = 0;
        _collapsedCaptionWidth = 0;
        ( Parent as Layoutable )?.InvalidateMeasure();
    }

    /// <summary>Opens the group's commands below another control, as More groups does for a group it holds.</summary>
    public void OpenAt( Control target ) => _flyout.ShowAt( target );

    /// <summary>Whether the group's commands are open in their popup.</summary>
    public bool CommandsOpen => _flyout.IsOpen;

    private const int CollapsedCaptionLines = 2;

    /// <summary>The trigger's own padding and border around the caption, so that no word has to break inside itself.</summary>
    private const double CollapsedCaptionInset = 20;

    private double _collapsedCaptionWidth;

    private double CollapsedCaptionWidth()
    {
        if ( _collapsedCaptionWidth > 0 )
            return _collapsedCaptionWidth;
        var caption = _shortLabel.Text ?? "";
        var longestWord = caption.Split( ' ', StringSplitOptions.RemoveEmptyEntries ).Select( word => TextWidth( word ) ).DefaultIfEmpty( 0 ).Max();
        var whole = TextWidth( caption );
        return _collapsedCaptionWidth = Math.Ceiling( Math.Max( longestWord, whole / CollapsedCaptionLines ) + CollapsedCaptionInset );
    }

    /// <summary>
    /// Commands of a collapsed group join the group while they are measured. Outside the window they would take the styles of the
    /// bare Fluent theme and keep them once the group shows them again: wide grey buttons without icons (#573).
    /// </summary>
    private double MeasureCommands()
    {
        var shown = Child;
        var reached = FocusInside( shown );
        if ( _full.Parent is null )
        {
            Child = _full;
        }

        _full.Measure( Avalonia.Size.Infinity );
        var width = Math.Ceiling( _full.DesiredSize.Width + Padding.Left + Padding.Right + BorderThickness.Right );
        Child = shown;
        if ( reached is { } method && shown is { IsKeyboardFocusWithin: false } )
        {
            shown.Focus( method );
        }
        return width;
    }

    private double MeasureFullCommands()
    {
        _metricsChanged = false;
        _full.Classes.Remove( StudioClasses.RibbonCompact );
        var width = MeasureCommands();
        _full.Classes.Set( StudioClasses.RibbonCompact, Size == RibbonGroupSize.Compact );
        return width;
    }

    private double FullWidth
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

    public double WidthFor( RibbonGroupSize size ) => size switch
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

    public void Show( RibbonGroupSize size )
    {
        if ( size == Size )
            return;
        Size = size;
        var reached = FocusInside( this ) ?? FocusInside( _full );
        if ( CommandsOpen )
        {
            _flyout.Hide();
        }
        _full.Classes.Set( StudioClasses.RibbonCompact, size == RibbonGroupSize.Compact );
        Child = size == RibbonGroupSize.Collapsed || CommandsOpen ? _button : _full;
        if ( reached is { } method && !IsKeyboardFocusWithin )
        {
            TakeFocus( method );
        }
    }

    /// <summary>Whether the keyboard can stop in the group: at the button of a folded group or at a command that is not off.</summary>
    internal bool HasStop => ReferenceEquals( Child, _button ) || FirstCommand() is not null;

    /// <summary>Gives the focus to the button of a folded group or to its first command, or to the tab of the page while every command is off.</summary>
    internal void TakeFocus( NavigationMethod method )
    {
        var stop = ReferenceEquals( Child, _button ) ? _button : FirstCommand() ?? this.GetLogicalAncestors().OfType<TabItem>().FirstOrDefault();
        stop?.Focus( method );
    }

    private InputElement? FirstCommand() =>
        _full.GetLogicalDescendants().OfType<InputElement>().FirstOrDefault( command => command is { Focusable: true, IsEffectivelyEnabled: true } );
}
