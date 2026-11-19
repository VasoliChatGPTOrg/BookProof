using Avalonia.Automation;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.VisualTree;

namespace BookProof.App.Workspace;

public enum DockRegion
{
    Left, Right, Bottom
}

/// <summary>A tabbed native workspace. Content instances survive moving, hiding and floating.</summary>
public sealed partial class DockWorkspace
{
    private const double BottomDropFraction = .8;
    private const double LeftDropFraction = .2;
    private const double RightDropFraction = .7;
    private const double DraggingOpacity = .85;
    private readonly Window _owner;
    private readonly Grid _grid;
    private readonly Dictionary<DockRegion, TabControl> _regions = [];
    private readonly Dictionary<string, Pane> _panes = [];
    private readonly Dictionary<DockRegion, string[]> _defaults = [];

    private bool _shuttingDown;

    public event Action? LayoutChanging;

    public event Action? LayoutMutationCompleted;

    public event Action? LayoutChanged;

    public event Action<string, bool>? PinChanged;

    public Func<bool>? CanModifyLayout { get; set; }

    public Control ContentFor( string id ) => _panes[ id ].Content;

    public string? LastSelectedId { get; private set; }

    public IEnumerable<string> PaneIds => _panes.Keys;

    public DockRegion RegionFor( string id ) => _panes[ id ].Region;

    public bool IsPinned( string id ) => _panes[ id ].Pinned;

    public bool IsFloating( string id ) => _panes[ id ].Floating is not null;

    public bool IsHidden( string id ) => _panes[ id ].Tab is null && _panes[ id ].Floating is null;

    public Window? FloatingWindow( string id ) => _panes[ id ].Floating;

    public bool IsSelected( string id ) => _panes[ id ].Floating?.IsVisible == true || _panes[ id ].Tab is not null && _regions[ _panes[ id ].Region ].SelectedItem == _panes[ id ].Tab;

    public string? SelectedId( DockRegion region ) => _regions.GetValueOrDefault( region )?.SelectedItem is TabItem tab ? tab.Tag as string : null;

    public int Count( DockRegion region ) => _regions.GetValueOrDefault( region )?.Items.OfType<TabItem>().Count( tab => tab.IsVisible ) ?? 0;

    public event EventHandler<KeyEventArgs>? FloatingKeyDown;

    public DockWorkspace( Window owner, Grid coordinateRoot, IReadOnlyDictionary<DockRegion, TabControl> regions, params ( string Id, string Title, TabItem Tab, DockRegion Region )[] panes )
    {
        _owner = owner;
        _grid = coordinateRoot;
        AttachClosingIntent();
        foreach ( var ( region, tabs ) in regions )
        {
            _regions[ region ] = tabs;
            _defaults[ region ] = panes.Where( pane => pane.Region == region ).Select( pane => pane.Id ).ToArray();
            _logicalOrder[ region ] = _defaults[ region ].ToList();
            tabs.SelectionChanged += ( _, args ) =>
            {
                if ( !ReferenceEquals( args.Source, tabs ) )
                    return;
                LastSelectedId = ( tabs.SelectedItem as TabItem )?.Tag as string;
                NotifyLayoutChanged();
            };
        }
        foreach ( var ( id, title, tab, region ) in panes )
        {
            if ( tab.Content is not Control content )
            {
                throw new ArgumentException( UiText.DockedToolsRequireControlContent );
            }

            tab.Content = null;
            _regions[ region ].Items.Remove( tab );
            var pane = new Pane( id, title, content, region )
            {
                OriginalTab = tab
            };
            _panes.Add( id, pane );
            tab.ContextMenu = PaneContextMenu( pane );
            tab.TemplateApplied += ( _, args ) =>
            {
                if ( args.NameScope.Find( "PART_ContentPresenter" ) is Control handle )
                {
                    EnableDrag( handle, pane );
                }
            };
            Dock( pane, region );
        }
        owner.Closed += ( _, _ ) =>
        {
            _shuttingDown = true;
            foreach ( var pane in _panes.Values )
            {
                pane.Floating?.Close();
            }
        };
    }

    public void Dock( string id, DockRegion region )
    {
        if ( _regions.ContainsKey( region ) )
        {
            Dock( _panes[ id ], region );
        }
    }

    public void Float( string id ) => Float( _panes[ id ] );

    public void Hide( string id )
    {
        if ( CanModifyLayout?.Invoke() == false )
            return;
        using var mutation = BeginLayoutChange();
        Detach( _panes[ id ] );
        UpdateRegions();
    }

    public void Pin( string id, bool pinned )
    {
        if ( CanModifyLayout?.Invoke() == false )
            return;
        using var mutation = BeginLayoutChange();
        _panes[ id ].Pinned = pinned;
        PinChanged?.Invoke( id, pinned );
        UpdateRegions();
    }

    private IEnumerable<MenuItem> DockDestinations( Pane pane )
    {
        foreach ( var region in _regions.Keys )
        {
            var item = new MenuItem
            {
                Header = region switch
                {
                    DockRegion.Left => UiText.DockLeft,
                    DockRegion.Right => UiText.DockRight,
                    _ => UiText.DockBottom
                }
            };
            item.Click += ( _, _ ) => Dock( pane, region );
            yield return item;
        }
    }

    private ContextMenu PaneContextMenu( Pane pane )
    {
        var menu = new ContextMenu();
        foreach ( var destination in DockDestinations( pane ) )
        {
            menu.Items.Add( destination );
        }
        var floating = new MenuItem
        {
            Header = UiText.FloatInSeparateWindow
        };
        floating.Click += ( _, _ ) => Float( pane );
        menu.Items.Add( floating );
        var pin = new MenuItem
        {
            Header = UiText.PinPanel,
            ToggleType = MenuItemToggleType.CheckBox
        };
        pin.Click += ( _, _ ) => Pin( pane.Id, !pane.Pinned );
        menu.Items.Add( pin );
        var hide = new MenuItem
        {
            Header = UiText.HidePanel
        };
        hide.Click += ( _, _ ) => Hide( pane.Id );
        menu.Items.Add( hide );
        menu.Opening += ( _, _ ) =>
        {
            pin.IsChecked = pane.Pinned;
            foreach ( var item in menu.Items.OfType<MenuItem>() )
            {
                item.IsEnabled = CanModifyLayout?.Invoke() != false;
            }
        };
        return menu;
    }

    private void AttachClosingIntent()
    {
        _owner.Closing += ( _, args ) =>
        {
            _shuttingDown = !args.Cancel;
            Avalonia.Threading.Dispatcher.UIThread.Post( () =>
            {
                if ( _owner.IsVisible )
                {
                    _shuttingDown = false;
                }
            } );
        };
    }

    public void Show( string id, bool activate = true )
    {
        if ( CanModifyLayout?.Invoke() == false )
            return;
        var pane = _panes[ id ];
        LastSelectedId = id;
        if ( pane.Floating is not null )
        {
            if ( activate )
            {
                pane.Floating.Activate();
            }

            return;
        }
        if ( pane.Tab is null )
        {
            Dock( pane, pane.Region );
        }

        _regions[ pane.Region ].SelectedItem = pane.Tab;
    }

    public void Reset()
    {
        foreach ( var ( region, ids ) in _defaults )
        {
            _logicalOrder[ region ] = ids.ToList();
        }

        foreach ( var ( region, ids ) in _defaults )
        {
            foreach ( var id in ids )
            {
                Dock( _panes[ id ], region );
            }
        }
    }

    private Control Header( Pane pane )
    {
        var label = new TextBlock
        {
            Text = pane.Title,
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = new Cursor( StandardCursorType.SizeAll ),
            Margin = new Thickness( 0, 0, 6, 0 )
        };
        ToolTip.SetTip( label, UiText.DragToMoveThisTabDragOutsideTheWorkspace );
        var menuButton = new Button
        {
            Content = "⋯",
            FontSize = 14,
            Padding = new Thickness( 5, 0 ),
            MinHeight = 20,
            Background = Brushes.Transparent
        };
        ToolTip.SetTip( menuButton, UiText.MoveFloatOrHidePanel );
        var menu = new MenuFlyout();
        AutomationProperties.SetName( menuButton, UiText.Format( UiText.PanelOptionsFor, pane.Title ) );
        foreach ( var destination in DockDestinations( pane ) )
        {
            menu.Items.Add( destination );
        }
        var hide = new MenuItem
        {
            Header = UiText.HidePanelReopenFromView
        };
        hide.Click += ( _, _ ) => Hide( pane.Id );
        menu.Items.Add( hide );
        menuButton.Flyout = menu;
        var header = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children = { label, menuButton }
        };
        return header;
    }

    private void EnableDrag( Control handle, Pane pane )
    {
        Point? start = null;
        var moved = false;
        handle.PointerPressed += ( _, e ) =>
        {
            if ( !e.GetCurrentPoint( handle ).Properties.IsLeftButtonPressed )
                return;
            start = e.GetPosition( _grid );
            moved = false;
            e.Pointer.Capture( handle );
            if ( pane.Tab is not null )
            {
                _regions[ pane.Region ].SelectedItem = pane.Tab;
            }

            e.Handled = true;
        };
        handle.PointerMoved += ( _, e ) =>
        {
            if ( start is not { } p )
                return;
            var current = e.GetPosition( _grid );
            moved |= StudioControls.ExceedsDragThreshold( p, current );
            if ( moved )
            {
                _grid.Opacity = DraggingOpacity;
            }
        };
        handle.PointerReleased += ( _, e ) =>
        {
            var wasDragging = start is not null && moved;
            start = null;
            moved = false;
            _grid.Opacity = 1;
            e.Pointer.Capture( null );
            if ( !wasDragging )
                return;
            var point = e.GetPosition( _grid );
            if ( !new Rect( _grid.Bounds.Size ).Contains( point ) )
            {
                Float( pane );
                return;
            }
            var region = RegionAt( point );
            var target = _regions[ region ];
            var index = target.Items.OfType<TabItem>().TakeWhile( tab =>
            {
                var header = tab.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault();
                var origin = header?.TranslatePoint( default, _grid );
                return origin is null || point.X > origin.Value.X + header!.Bounds.Width / 2;
            } ).Count();
            Dock( pane, region, index );
            e.Handled = true;
        };
        handle.PointerCaptureLost += ( _, _ ) =>
        {
            start = null;
            moved = false;
            _grid.Opacity = 1;
        };
    }

    private DockRegion RegionAt( Point point )
    {
        foreach ( var ( region, tabs ) in _regions )
        {
            var origin = tabs.TranslatePoint( default, _grid );
            if ( tabs.IsVisible && origin is not null && new Rect( origin.Value, tabs.Bounds.Size ).Contains( point ) )
                return region;
        }
        if ( point.Y > _grid.Bounds.Height * BottomDropFraction )
            return DockRegion.Bottom;
        if ( point.X < _grid.Bounds.Width * LeftDropFraction )
            return DockRegion.Left;
        if ( point.X > _grid.Bounds.Width * RightDropFraction )
            return DockRegion.Right;
        return DockRegion.Bottom;
    }

    private void Detach( Pane pane )
    {
        if ( pane.Tab is not null )
        {
            pane.Tab.Content = null;
            _regions[ pane.Region ].Items.Remove( pane.Tab );
            pane.Tab = null;
        }
        if ( pane.Floating is not null )
        {
            var window = pane.Floating;
            pane.Bounds = CaptureBounds( window );
            pane.Floating = null;
            if ( window.Content is DockPanel panel )
            {
                panel.Children.Remove( pane.Content );
            }

            window.Content = null;
            window.Close();
        }
    }

    private void Dock( Pane pane, DockRegion region, int? index = null )
    {
        if ( CanModifyLayout?.Invoke() == false || !_regions.ContainsKey( region ) )
            return;
        using var mutation = BeginLayoutChange();
        var order = LogicalOrderFor( region );
        var visible = _regions[ region ].Items.OfType<TabItem>().Where( tab => tab != pane.Tab ).ToArray();
        if ( index.HasValue && pane.Region == region && pane.Tab is not null && _regions[ region ].Items.IndexOf( pane.Tab ) < index.Value )
        {
            index --;
        }

        if ( pane.Region != region || index.HasValue || !order.Contains( pane.Id ) )
        {
            LogicalOrderFor( pane.Region ).Remove( pane.Id );
            var before = index is { } requested ? visible.ElementAtOrDefault( Math.Clamp( requested, 0, visible.Length ) )?.Tag as string : null;
            var position = before is null ? order.Count : Math.Max( 0, order.IndexOf( before ) );
            order.Insert( position, pane.Id );
        }
        Detach( pane );
        pane.Region = region;
        pane.Tab = pane.OriginalTab;
        pane.Tab.Content = pane.Content;
        pane.Tab.Tag = pane.Id;
        var tabs = _regions[ region ];
        var slot = order.TakeWhile( id => id != pane.Id ).Count( id => _panes.TryGetValue( id, out var other ) && other.Tab is not null && other.Region == region );
        tabs.Items.Insert( Math.Clamp( slot, 0, tabs.ItemCount ), pane.Tab );
        tabs.SelectedItem = pane.Tab;
        UpdateRegions();
    }

    private void Float( Pane pane )
    {
        if ( CanModifyLayout?.Invoke() == false )
            return;
        if ( pane.Floating is { } existing )
        {
            existing.Activate();
            return;
        }
        using var mutation = BeginLayoutChange();
        Detach( pane );
        var window = new Window
        {
            Title = UiText.Format( UiText.BookProof, pane.Title ),
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Classes = { "studio", "studio-floating-tool-window" }
        };
        var panel = new DockPanel();
        var header = new Border
        {
            Child = Header( pane ),
            Padding = new Thickness( 10, 6 ),
            Classes = { "studio-source" }
        };
        DockPanel.SetDock( header, Avalonia.Controls.Dock.Top );
        panel.Children.Add( header );
        panel.Children.Add( pane.Content );
        window.Content = panel;
        pane.Floating = window;
        window.Activated += ( _, _ ) =>
        {
            LastSelectedId = pane.Id;
            NotifyLayoutChanged();
        };
        window.KeyDown += ( sender, e ) => FloatingKeyDown?.Invoke( sender, e );
        window.Closing += ( _, args ) =>
        {
            if ( _shuttingDown || pane.Floating != window )
                return;
            if ( CanModifyLayout?.Invoke() == false )
            {
                args.Cancel = true;
                return;
            }
            pane.Bounds = CaptureBounds( window );
            pane.Floating = null;
            panel.Children.Remove( pane.Content );
            window.Content = null;
            Dock( pane, pane.Region );
        };
        PlaceFloatingWindow( window, pane.Bounds );
        window.Show( _owner );
        UpdateRegions();
    }

    private void UpdateRegions()
    {
        foreach ( var ( region, tabs ) in _regions )
        {
            tabs.IsVisible = tabs.ItemCount > 0;
        }

        NotifyLayoutChanged();
    }

    private sealed class Pane( string id, string title, Control content, DockRegion region )
    {
        public string Id { get; } = id;
        public string Title { get; } = title;
        public Control Content { get; } = content;
        public DockRegion Region { get; set; } = region;
        public FloatingToolBounds? Bounds { get; set; }
        public bool Pinned { get; set; }
        public required TabItem OriginalTab { get; init; }
        public TabItem? Tab { get; set; }
        public Window? Floating { get; set; }
    }
}
