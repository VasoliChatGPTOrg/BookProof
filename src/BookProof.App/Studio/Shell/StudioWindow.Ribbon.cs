using Avalonia.Automation;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.VisualTree;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Button[] _compactingActions = [];
    private Control? _ribbonIdentity;
    private Control? _ribbonActions;

    /// <summary>Keep the V17 header order while migrating tabs with host-specific controls to independent registrations.</summary>
    private IEnumerable<TabItem> BuildRibbonPages()
    {
        List<( int Order, Func<TabItem> Build )> pages = [
            ( 10, HomeRibbonTab ),
            ( 20, StylesRibbonTab ),
            ( 30, DesignRibbonTab ),
            ( 40, InsertRibbonTab ),
            ( 60, EpubRibbonTab ),
            ( 70, ProofingRibbonTab ),
            ( 90, ValidationRibbonTab ),
            ( 100, CompareRibbonTab ),
            ( 110, ViewRibbonTab ),
            ( 120, ReadingRibbonTab ),
            ( 130, AnnotationsRibbonTab ) ];
        foreach ( var print in PrintRibbons.Layouts )
        {
            pages.Add( ( 80, () => PrintRibbonPage( print ) ) );
        }
        foreach ( var page in _runtime.Ribbons.Pages )
        {
            pages.Add( ( page.Order, () => RibbonTab( page.Tab, page.Title() ) ) );
        }

        var seen = new HashSet<StudioRibbonTab>();
        foreach ( var ( _, build ) in pages.OrderBy( entry => entry.Order ) )
        {
            var tab = build();
            var id = ( StudioRibbonTab ) tab.Tag!;
            if ( !seen.Add( id ) )
            {
                throw new InvalidOperationException( UiText.Format( UiText.InvalidRibbonRegistration, id ) );
            }
            yield return tab;
        }
    }

    private TabControl BuildRibbon()
    {
        Ribbon.VerticalAlignment = VerticalAlignment.Top;
        Ribbon.ZIndex = 1;
        foreach ( var tab in BuildRibbonPages() )
        {
            Ribbon.Items.Add( tab );
        }

        _contextTabs = [ .. _runtime.Ribbons.ContextTabs.Select( entry => RibbonTab( entry.Tab, entry.Title() ) ) ];
        var identity = HeaderQuickAccess();
        var actions = RibbonActions();
        _ribbonIdentity = identity;
        _ribbonActions = actions;
        ( string Part, Control Content )[] chrome = [
            ( "PART_RibbonIdentity", identity ),
            ( "PART_RibbonDocument", _ribbon.DocumentTitle ),
            ( "PART_RibbonOverflow", RibbonOverflow() ),
            ( "PART_RibbonActions", actions ) ];
        identity.SizeChanged += RibbonChromeSizeChanged;
        actions.SizeChanged += RibbonChromeSizeChanged;
        _ribbon.Save.SizeChanged += RibbonChromeSizeChanged;
        Ribbon.TemplateApplied += ( _, e ) => PlaceRibbonChrome( e.NameScope, chrome );
        // An items control remembers its last focused descendant as the place where Tab enters it again; Tab would then skip
        // the ribbon tabs, the window chrome and every command before that one. Tab always enters at the selected ribbon tab.
        Ribbon.AddHandler( GotFocusEvent,
            ( _, _ ) => KeyboardNavigation.SetTabOnceActiveElement( Ribbon, Ribbon.ContainerFromIndex( Ribbon.SelectedIndex ) ),
            RoutingStrategies.Bubble,
            true );
        SelectRibbonTab( State.RibbonTab );
        SetRibbonCollapsed( State.RibbonCollapsed );
        return Ribbon;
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

    /// <summary>Command search, settings, ribbon collapse, Save and Export stay reachable at the end of the tab row.</summary>
    private StackPanel RibbonActions()
    {
        var search = OutlineCommand( "search-everywhere", UiText.SearchEverywhere, "search" );
        search.Classes.Add( StudioClasses.CommandSearch );
        search.HorizontalContentAlignment = HorizontalAlignment.Left;
        ToolTip.SetTip( search, UiText.Format( UiText.SearchEverywhereWithShortcuts, ShortcutConvention.Current.CommandSearchShortcuts ) );
        var collapse = IconCommand( "collapse-ribbon", UiText.CollapseRibbon, "chevron-down" );
        collapse.Classes.Add( StudioClasses.Markers.RibbonToggle );
        var layouts = WorkspaceLayoutPicker();
        _compactingActions = [ layouts, search ];
        var actions = Row( layouts, search, collapse );
        AddWindowButtons( actions );
        return actions;
    }

    private ContentControl BuildStyleGallery() => _ribbon.Gallery;

    private Button IconCommand( string id, string label, string icon, string surface = StudioClasses.IconCommand, bool checkable = false )
    {
        var button = Cmd( id, label, icon, checkable: checkable );
        button.Content = Glyph( icon );
        button.Classes.Add( surface );
        return button;
    }

    private Button OutlineCommand( string id, string label, string icon )
    {
        var button = Cmd( id, label, icon );
        button.Classes.Remove( StudioClasses.Command );
        button.Classes.Add( StudioClasses.Outline );
        return button;
    }

    private StudioRibbonTab SelectedRibbonTab => SelectedTab( Ribbon, ActiveWorkspace.First );

    private void SelectRibbonTab( StudioRibbonTab tab )
    {
        tab = WorkspaceTabs.NormalizeRibbon( tab );
        // An edition can keep the workspace layout and omit the feature that supplied its first tab.
        var selected = FindAvailableTab( tab ) ?? FindAvailableTab( ActiveWorkspace.First ) ?? FindAvailableTab( StudioRibbonTab.View );
        if ( selected is null )
            return;
        selected.IsVisible = true;
        Ribbon.SelectedItem = selected;
        return;

        TabItem? FindAvailableTab( StudioRibbonTab id ) =>
            Ribbon.Items.OfType<TabItem>().FirstOrDefault( item => Equals( item.Tag, id ) && RibbonTabAvailable( item ) );
    }

    private void AttachRibbonActions()
    {
        Ribbon.SelectionChanged += ( _, e ) =>
        {
            if ( !ReferenceEquals( e.Source, Ribbon ) )
                return;
            State.RibbonTab = SelectedRibbonTab;
            FollowPrintRibbon();
            FitRibbonHeader();
            if ( State.RibbonCollapsed && Ribbon.IsKeyboardFocusWithin )
            {
                PeekRibbon( true );
            }
        };
        Ribbon.AddHandler( PointerPressedEvent,
            ( _, e ) =>
        {
            var header = ( e.Source as Visual )?.GetSelfAndVisualAncestors().OfType<TabItem>().FirstOrDefault( t => Ribbon.Items.Contains( t ) );
            if ( header is null )
                return;
            switch ( e.ClickCount )
            {
                case 1 when State.RibbonCollapsed:
                    PeekRibbon( true );
                    break;
                case 2:
                    SetRibbonCollapsed( !State.RibbonCollapsed );
                    e.Handled = true;
                    break;
            }
        },
            RoutingStrategies.Tunnel,
            true );
        AddHandler( KeyDownEvent,
            ( _, e ) =>
        {
            if ( e.Key == Key.Escape && Ribbon.Classes.Contains( StudioClasses.Peeking ) )
            {
                PeekRibbon( false );
                e.Handled = true;
                return;
            }
            if ( e.Key != Key.F1 || !ShortcutConvention.Current.IsCommand( e.KeyModifiers ) )
                return;
            e.Handled = true;
            SetRibbonCollapsed( !State.RibbonCollapsed );
        },
            RoutingStrategies.Tunnel,
            true );
        AddHandler( PointerPressedEvent,
            ( _, e ) =>
        {
            if ( e.Source is Visual target && !target.GetSelfAndVisualAncestors().Contains( Ribbon ) )
            {
                PeekRibbon( false );
            }
        },
            RoutingStrategies.Tunnel,
            true );
        Deactivated += ( _, _ ) => PeekRibbon( false );
        SetRibbonCollapsed( State.RibbonCollapsed );
    }

    private void PeekRibbon( bool open )
    {
        Ribbon.Classes.Set( StudioClasses.Peeking, open && State.RibbonCollapsed );
        Grid.SetRowSpan( Ribbon, open && State.RibbonCollapsed ? 2 : 1 );
    }

    private void ApplyRibbonHeight() =>
        Shell.RowDefinitions[ 0 ].Height = new( StudioLayout.Number( "Ribbon.TabHeight", this ) + ( State.RibbonCollapsed ? 0 : StudioLayout.Number( "Ribbon.Height", this ) ) );

    private void SetRibbonCollapsed( bool collapsed )
    {
        State.RibbonCollapsed = collapsed;
        PeekRibbon( false );
        ApplyRibbonHeight();
        Ribbon.Classes.Set( StudioClasses.Collapsed, collapsed );
        var label = collapsed ? UiText.ExpandRibbon : UiText.CollapseRibbon;
        foreach ( var button in ( Commands.GetValueOrDefault( "collapse-ribbon" ) ?? [] ).OfType<Button>() )
        {
            var icon = Glyph( "chevron-down" );
            if ( !collapsed )
            {
                icon.RenderTransform = new RotateTransform( 180 );
            }

            button.Content = button.Classes.Contains( StudioClasses.Markers.RibbonToggle ) ? icon : Row( icon, Text( label ) );
            AutomationProperties.SetName( button, label );
            ToolTip.SetTip( button, UiText.Format( UiText.CommandWithShortcut, label, ShortcutConvention.Current.Describe( Key.F1, ShortcutKeys.Command ) ) );
        }
    }
}
