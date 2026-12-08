using AngleSharp.Dom;
using Avalonia.Controls.Chrome;
using Avalonia.Input;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private TabItem[] _contextTabs = [];
    private readonly Button _tabOverflow = new();
    private readonly Dictionary<TabItem, double> _tabWidths = [];
    private readonly SuppressionScope _fittingHeader = new();

    private void ConfigureRibbonTitleBar()
    {
        if ( !App.DrawsWindowChrome )
            return;
        WindowDecorations = WindowDecorations.BorderOnly;
        ExtendClientAreaToDecorationsHint = true;
        ExtendClientAreaTitleBarHeightHint = StudioLayout.Number( "Ribbon.TabHeight" );
    }

    private void AddWindowButtons( Panel actions )
    {
        if ( !App.DrawsWindowChrome )
            return;
        WindowDecorationProperties.SetElementRole( _ribbon.DocumentTitle, WindowDecorationsElementRole.TitleBar );
        _ribbon.DocumentTitle.Background = Brushes.Transparent;
        foreach ( var ( label, glyph, role ) in new[]
        {
            ( UiText.WindowMinimize, "−", WindowDecorationsElementRole.MinimizeButton ),
            ( UiText.WindowMaximizeRestore, "□", WindowDecorationsElementRole.MaximizeButton ),
            ( UiText.WindowClose, "×", WindowDecorationsElementRole.CloseButton )
        } )
        {
            var button = new Button
            {
                Content = glyph,
                Width = StudioLayout.Number( "Ribbon.CaptionWidth" ),
                Classes = { StudioClasses.Command }
            };
            Describe( button, label );
            WindowDecorationProperties.SetElementRole( button, role );
            button.Click += ( _, _ ) =>
            {
                if ( role == WindowDecorationsElementRole.CloseButton )
                {
                    Close();
                }
                else
                {
                    WindowState = role == WindowDecorationsElementRole.MinimizeButton ? WindowState.Minimized :
                        WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
                }
            };
            actions.Children.Add( button );
        }
    }

    private Button RibbonOverflow()
    {
        _tabOverflow.Content = Glyph( "chevron-down" );
        Describe( _tabOverflow, UiText.MoreTabs );
        var menu = new MenuFlyout();
        menu.Opening += ( _, _ ) =>
        {
            menu.Items.Clear();
            foreach ( var tab in Ribbon.Items.OfType<TabItem>().Where( tab => !tab.IsVisible && RibbonTabAvailable( tab ) ) )
            {
                var item = new MenuItem
                {
                    Header = tab.Header
                };
                item.Click += ( _, _ ) =>
                {
                    if ( tab.Tag is StudioRibbonTab builtIn )
                    {
                        SelectRibbonTab( builtIn );
                    }
                    else
                    {
                        // A workspace's own tab has no built-in identity; it is selected as the item it is.
                        tab.IsVisible = true;
                        Ribbon.SelectedItem = tab;
                    }

                    if ( State.RibbonCollapsed )
                    {
                        PeekRibbon( true );
                    }
                    tab.Focus();
                };
                menu.Items.Add( item );
            }
        };
        _tabOverflow.Flyout = menu;
        return _tabOverflow;
    }

    /// <summary>
    /// The open workspace decides which ribbons exist: Compare, for one, only while the comparison workspace is open.
    /// Contextual tabs follow the selection in every workspace.
    /// </summary>
    private bool RibbonTabAvailable( TabItem tab ) => _contextTabs.Contains( tab ) || _customTabs.Contains( tab ) || tab.Tag is StudioRibbonTab id && ActiveWorkspace.Offers( id );

    /// <summary>Whether the tab has a place in the header; the workspace's other tabs open from More tabs.</summary>
    private bool RibbonTabPlaced( TabItem tab ) => _contextTabs.Contains( tab ) || _customTabs.Contains( tab ) || tab.Tag is StudioRibbonTab id && ActiveWorkspace.Tabs.Contains( id );

    private void RibbonChromeSizeChanged( object? sender, SizeChangedEventArgs args )
    {
        if ( args.WidthChanged )
        {
            FitRibbonHeader();
        }
    }

    private double RibbonChromeWidth()
    {
        var identity = _ribbonIdentity?.DesiredSize.Width ?? 0;
        var actions = _ribbonActions?.DesiredSize.Width ?? 0;
        // A phone header hides the document title (#573), so it reserves no title width.
        var title = _ribbon.DocumentTitle.IsVisible;
        var fallback = Math.Max( identity, 120 ) + Math.Max( actions, OperatingSystem.IsMacOS() ? 82 : 180 )
            + ( title ? StudioLayout.Number( "Ribbon.HeaderMinimumTitle" ) : 0 );
        var titleMargin = StudioLayout.Metric<Thickness>( "Title.Margin" );
        var headerMargin = StudioLayout.Metric<Thickness>( "Ribbon.HeaderMargin" );
        var measured = identity + actions + _ribbon.Save.DesiredSize.Width +
            titleMargin.Left + titleMargin.Right + headerMargin.Left + headerMargin.Right + StudioLayout.Number( "Title.ColumnGap" )
            + ( title ? StudioLayout.Number( "Ribbon.HeaderMinimumTitleText" ) : 0 );
        return Math.Max( fallback, measured );
    }

    private void FitRibbonHeader()
    {
        if ( _fittingHeader.Suppressed || Ribbon.Items.Count == 0 )
            return;
        using ( _fittingHeader.Enter() )
        {
            var available = ClientSize.Width > 0 ? ClientSize.Width : Width;
            var budget = Math.Max( 0, available - RibbonChromeWidth() );
            foreach ( var hidden in Ribbon.Items.OfType<TabItem>().Where( tab => !RibbonTabAvailable( tab ) ) )
            {
                hidden.IsVisible = false;
            }
            var tabs = Ribbon.Items.OfType<TabItem>().Where( RibbonTabAvailable ).ToArray();
            foreach ( var tab in tabs.Where( tab => !_tabWidths.ContainsKey( tab ) ) )
            {
                var text = Text( ( string ) tab.Header! );
                text.Measure( Size.Infinity );
                _tabWidths[ tab ] = Math.Ceiling( text.DesiredSize.Width + StudioLayout.Metric<Thickness>( "Ribbon.TabPadding" ).Left * 2 + 5 );
            }
            bool Shown( TabItem tab ) => RibbonTabPlaced( tab ) || ReferenceEquals( Ribbon.SelectedItem, tab );
            var total = tabs.Where( Shown ).Sum( tab => _tabWidths[ tab ] );
            var overflow = total > budget || !tabs.All( Shown );
            if ( overflow )
            {
                budget -= StudioLayout.Number( "Ribbon.CaptionWidth" );
            }
            var used = Ribbon.SelectedItem is TabItem selected ? _tabWidths.GetValueOrDefault( selected ) : 0;
            foreach ( var tab in tabs )
            {
                var active = ReferenceEquals( Ribbon.SelectedItem, tab );
                tab.IsVisible = active || RibbonTabPlaced( tab ) && used + _tabWidths[ tab ] <= budget;
                if ( tab.IsVisible && !active )
                {
                    used += _tabWidths[ tab ];
                }
            }
            _tabOverflow.IsVisible = tabs.Any( tab => !tab.IsVisible );
        }
    }

    private IElement? RibbonElement()
    {
        if ( PdfFocused || ActiveBuffer is not { Error: null } buffer || Session.BookFor( buffer.Side )?.FindDocument( buffer.Path ) is null )
            return null;
        var view = State.ViewFor( buffer.Side, buffer.Path );
        var position = view.Selection?.Active ?? view.Position;
        if ( position is null )
            return null;
        var model = SourceLocationModel( buffer );
        var offset = position.SourceOffset ?? model.SourceOffsetAtLocation( position );
        return offset is { } value ? model.ElementAtSourceOffset( value ) :
            position.BlockIndex is { } index and >= 0 && index < model.Blocks.Count ? model.Blocks[ index ] : null;
    }

    private bool RibbonElementIsInside( string tag )
    {
        for ( var element = RibbonElement(); element is not null; element = element.ParentElement )
        {
            if ( element.LocalName == tag )
                return true;
        }
        return false;
    }

    private readonly HashSet<StudioRibbonTab> _availableContexts = [];

    private void UpdateRibbonContext( IElement? selected )
    {
        _availableContexts.Clear();
        if ( !PdfFocused && ActiveBuffer is not null && ContentUsesCode )
        {
            _availableContexts.Add( StudioRibbonTab.Source );
        }
        for ( var element = selected; element is not null; element = element.ParentElement )
        {
            var types = element.GetAttribute( MarkupAttributes.EpubType );
            var role = element.GetAttribute( MarkupAttributes.Role );
            if ( NoteSemantics.IsNote( types, role ) || NoteSemantics.IsReference( types, role ) )
            {
                _availableContexts.Add( StudioRibbonTab.Footnote );
            }
            switch ( element.LocalName )
            {
                case HtmlTags.Table:
                    _availableContexts.Add( StudioRibbonTab.Table );
                    break;
                case HtmlTags.Image or HtmlTags.Figure:
                    _availableContexts.Add( StudioRibbonTab.Image );
                    break;
                case HtmlTags.Anchor when element.HasAttribute( MarkupAttributes.Href ):
                    _availableContexts.Add( StudioRibbonTab.Link );
                    break;
            }
        }
        foreach ( var tab in _contextTabs )
        {
            var available = _availableContexts.Contains( ( StudioRibbonTab ) tab.Tag! );
            if ( available == Ribbon.Items.Contains( tab ) )
                continue;
            if ( available )
            {
                Ribbon.Items.Add( tab );
            }
            else
            {
                if ( ReferenceEquals( tab, Ribbon.SelectedItem ) )
                {
                    SelectRibbonTab( ActiveWorkspace.First );
                }
                Ribbon.Items.Remove( tab );
            }
        }
        FitRibbonHeader();
        UpdateRibbonAvailability();
    }
}
