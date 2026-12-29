using AngleSharp.Dom;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Vipl.BookProof.Core;
using Vipl.BookProof.UI.Controls;
using Vipl.BookProof.UI.Localization;
using Vipl.BookProof.UI.Themes;
using static Vipl.BookProof.UI.Controls.StudioControls;

namespace Vipl.BookProof.Ribbon.Rendering;

/// <summary>Places workspace, custom and contextual tabs in one header across template and width changes.</summary>
public sealed class RibbonTabHeader( TabControl ribbon, Control documentTitle, Control save,
    Func<double> availableWidth, Func<WorkspaceDescriptor> workspace, Func<TabItem, bool> custom,
    Action<StudioRibbonTab> select, Action reveal )
{
    private Control? _ribbonIdentity;
    private Control? _ribbonActions;
    private TabItem[] _contextTabs = [];
    private readonly Button _tabOverflow = new();
    private readonly Dictionary<TabItem, double> _tabWidths = [];
    private Thickness _tabPadding;
    private readonly SuppressionScope _fittingHeader = new();

    public IReadOnlyList<TabItem> ContextTabs => _contextTabs;

    public void ForgetWidth( TabItem tab )
    {
        tab.SizeChanged -= TabSizeChanged;
        _tabWidths.Remove( tab );
    }

    // A detached caption cannot predict every fallback font. Keep the larger measurement once the
    // tab has its template, even when the next layout moves it into More tabs.
    private void TabSizeChanged( object? sender, SizeChangedEventArgs args )
    {
        if ( sender is not TabItem tab || !args.WidthChanged || args.NewSize.Width <= _tabWidths.GetValueOrDefault( tab ) )
            return;
        _tabWidths[ tab ] = Math.Ceiling( args.NewSize.Width );
        Fit();
    }

    public void Attach( TabItem[] contextual, Control identity, Control actions )
    {
        _contextTabs = contextual;
        _ribbonIdentity = identity;
        _ribbonActions = actions;
        ( string Part, Control Content )[] chrome = [
            ( "PART_RibbonIdentity", identity ),
            ( "PART_RibbonDocument", documentTitle ),
            ( "PART_RibbonOverflow", RibbonOverflow() ),
            ( "PART_RibbonActions", actions ) ];
        identity.SizeChanged += RibbonChromeSizeChanged;
        actions.SizeChanged += RibbonChromeSizeChanged;
        save.SizeChanged += RibbonChromeSizeChanged;
        ribbon.TemplateApplied += ( _, e ) => PlaceRibbonChrome( e.NameScope, chrome );
        // An items control remembers its last focused descendant as the place where Tab enters it again; Tab would then skip
        // the ribbon tabs, the window chrome and every command before that one. Tab always enters at the selected ribbon tab.
        ribbon.AddHandler( InputElement.GotFocusEvent,
            ( _, _ ) => KeyboardNavigation.SetTabOnceActiveElement( ribbon, ribbon.ContainerFromIndex( ribbon.SelectedIndex ) ),
            RoutingStrategies.Bubble,
            true );
    }

    /// <summary>
    /// The ribbon's tab row carries the window's chrome: the application identity before the tabs, then the book title and save
    /// state, then the command actions. A re-applied template takes the same controls from the presenters of the previous one.
    /// </summary>
    private static void PlaceRibbonChrome( INameScope parts, IEnumerable<( string Part, Control Content )> chrome )
    {
        foreach ( var ( part, content ) in chrome )
        {
            if ( content.Parent is ContentPresenter previous )
            {
                previous.Content = null;
            }

            if ( parts.Find<ContentPresenter>( part ) is { } presenter )
            {
                presenter.Content = content;
            }
        }
    }

    private Button RibbonOverflow()
    {
        _tabOverflow.Content = Glyph( "chevron-down" );
        _tabOverflow.Classes.Add( StudioClasses.Command );
        Describe( _tabOverflow, ControlsText.MoreTabs );
        var menu = new MenuFlyout();
        menu.Opening += ( _, _ ) =>
        {
            menu.Items.Clear();
            foreach ( var tab in ribbon.Items.OfType<TabItem>().Where( tab => !tab.IsVisible && Available( tab ) ) )
            {
                var item = new MenuItem
                {
                    Header = tab.Header
                };
                item.Click += ( _, _ ) =>
                {
                    if ( tab.Tag is StudioRibbonTab builtIn )
                    {
                        select( builtIn );
                    }
                    else
                    {
                        // A workspace's own tab has no built-in identity; it is selected as the item it is.
                        tab.IsVisible = true;
                        ribbon.SelectedItem = tab;
                    }

                    reveal();
                    tab.Focus();
                };
                menu.Items.Add( item );
            }
        };
        _tabOverflow.SizeChanged += RibbonChromeSizeChanged;
        _tabOverflow.Flyout = menu;
        return _tabOverflow;
    }

    /// <summary>
    /// The open workspace decides which ribbons exist: Compare, for one, only while the comparison workspace is open.
    /// Contextual tabs follow the selection in every workspace.
    /// </summary>
    public bool Available( TabItem tab ) => _contextTabs.Contains( tab ) || custom( tab ) || tab.Tag is StudioRibbonTab id && workspace().Offers( id );

    /// <summary>Whether the tab has a place in the header; the workspace's other tabs open from More tabs.</summary>
    private bool Placed( TabItem tab ) => _contextTabs.Contains( tab ) || custom( tab ) || tab.Tag is StudioRibbonTab id && workspace().Tabs.Contains( id );

    private void RibbonChromeSizeChanged( object? sender, SizeChangedEventArgs args )
    {
        if ( args.WidthChanged )
        {
            Fit();
        }
    }

    private double RibbonChromeWidth()
    {
        var identity = _ribbonIdentity?.DesiredSize.Width ?? 0;
        var actions = _ribbonActions?.DesiredSize.Width ?? 0;
        // A phone header hides the document title (#573), so it reserves no title width.
        var title = documentTitle.IsVisible;
        var fallback = Math.Max( identity, 120 ) + Math.Max( actions, OperatingSystem.IsMacOS() ? 82 : 180 )
            + ( title ? StudioLayout.Number( "Ribbon.HeaderMinimumTitle" ) : 0 );
        var titleMargin = StudioLayout.Metric<Thickness>( "Title.Margin" );
        var headerMargin = StudioLayout.Metric<Thickness>( "Ribbon.HeaderMargin", ribbon );
        var measured = identity + actions + save.DesiredSize.Width +
            titleMargin.Left + titleMargin.Right + headerMargin.Left + headerMargin.Right + StudioLayout.Number( "Title.ColumnGap" )
            + ( title ? StudioLayout.Number( "Ribbon.HeaderMinimumTitleText" ) : 0 );
        return Math.Max( fallback, measured );
    }

    // #647 and #421. The active tab cannot move into More tabs. On a compact desktop its caption must leave room for the window
    // buttons, on a phone for the command that collapses the ribbon, including after an interface language change.
    private double ActiveTabLimit( double width, bool overflow )
    {
        if ( documentTitle.IsVisible || _ribbonIdentity is null || _ribbonActions is null )
            return double.PositiveInfinity;
        return RibbonLayout.ActiveTabLimit( width, _ribbonIdentity.DesiredSize.Width, _ribbonActions.DesiredSize.Width,
            overflow ? _tabOverflow.DesiredSize.Width : null, StudioLayout.Number( "Ribbon.CaptionWidth" ) );
    }

    private static readonly FuncDataTemplate<string> CompactTabHeader = new( ( title, _ ) =>
    {
        var label = new TextBlock
        {
            Text = title,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        ToolTip.SetTip( label, title );
        return label;
    } );

    public void Fit()
    {
        if ( _fittingHeader.Suppressed || ribbon.Items.Count == 0 )
            return;
        using ( _fittingHeader.Enter() )
        {
            // #709. A per-window density change can shrink a tab. SizeChanged only records growth.
            var padding = StudioLayout.Metric<Thickness>( "Ribbon.TabPadding", ribbon );
            if ( padding != _tabPadding )
            {
                foreach ( var tab in _tabWidths.Keys.ToArray() )
                {
                    ForgetWidth( tab );
                }
                _tabPadding = padding;
            }
            var available = availableWidth();
            var budget = Math.Max( 0, available - RibbonChromeWidth() );
            foreach ( var hidden in ribbon.Items.OfType<TabItem>().Where( tab => !Available( tab ) ) )
            {
                hidden.IsVisible = false;
            }
            var tabs = ribbon.Items.OfType<TabItem>().Where( Available ).ToArray();
            foreach ( var tab in tabs.Where( tab => !_tabWidths.ContainsKey( tab ) ) )
            {
                var text = Text( ( string ) tab.Header! );
                text.FontFamily = ribbon.FontFamily;
                text.FlowDirection = ribbon.FlowDirection;
                text.Measure( Size.Infinity );
                tab.SizeChanged += TabSizeChanged;
                _tabWidths[ tab ] = Math.Ceiling( text.DesiredSize.Width + padding.Left + padding.Right + 5 );
            }
            bool Shown( TabItem tab ) => Placed( tab ) || ReferenceEquals( ribbon.SelectedItem, tab );
            var total = tabs.Where( Shown ).Sum( tab => _tabWidths[ tab ] );
            var overflow = total > budget || !tabs.All( Shown );
            if ( overflow )
            {
                budget -= Math.Max( _tabOverflow.DesiredSize.Width, StudioLayout.Number( "Ribbon.CaptionWidth" ) );
            }
            var limit = ActiveTabLimit( available, overflow );
            var used = ribbon.SelectedItem is TabItem selected ? _tabWidths.GetValueOrDefault( selected ) : 0;
            foreach ( var tab in tabs )
            {
                var active = ReferenceEquals( ribbon.SelectedItem, tab );
                if ( active && double.IsFinite( limit ) )
                {
                    tab.MaxWidth = limit;
                    tab.HeaderTemplate = CompactTabHeader;
                }
                else if ( ReferenceEquals( tab.HeaderTemplate, CompactTabHeader ) )
                {
                    tab.ClearValue( Layoutable.MaxWidthProperty );
                    tab.ClearValue( HeaderedContentControl.HeaderTemplateProperty );
                }
                tab.IsVisible = active || Placed( tab ) && used + _tabWidths[ tab ] <= budget;
                if ( tab.IsVisible && !active )
                {
                    used += _tabWidths[ tab ];
                }
            }
            _tabOverflow.IsVisible = tabs.Any( tab => !tab.IsVisible );
        }
    }

    private readonly RibbonContext _availableContexts = new();

    public bool ContextAvailable( StudioRibbonTab tab ) => _availableContexts.Contains( tab );

    public void UpdateContext( IElement? selected, bool code )
    {
        _availableContexts.Update( selected, code );
        for ( var index = 0; index < _contextTabs.Length; index ++ )
        {
            var tab = _contextTabs[ index ];
            var available = _availableContexts.Contains( ( StudioRibbonTab ) tab.Tag! );
            if ( available == ribbon.Items.Contains( tab ) )
                continue;
            if ( available )
            {
                // A surrounding object may become available after the inner tab has already opened.
                var next = _contextTabs.Skip( index + 1 ).FirstOrDefault( ribbon.Items.Contains );
                ribbon.Items.Insert( next is null ? ribbon.Items.Count : ribbon.Items.IndexOf( next ), tab );
            }
            else
            {
                if ( ReferenceEquals( tab, ribbon.SelectedItem ) )
                {
                    select( workspace().First );
                }
                ribbon.Items.Remove( tab );
            }
        }
        Fit();
    }
}
