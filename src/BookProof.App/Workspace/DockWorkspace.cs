using Avalonia.Automation;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.VisualTree;

namespace Vipl.BookProof.App.Workspace;

public enum DockRegion
{
    Left, Right, Bottom
}

/// <summary>A tabbed native workspace. Content instances survive moving, hiding and floating.</summary>
public sealed partial class DockWorkspace
{
    private const double DraggingOpacity = .85;
    private const int DropPreviewLayer = 100;
    private readonly Window _owner;
    private readonly Grid _grid;
    private readonly Dictionary<DockRegion, TabControl> _regions = [];
    private readonly Dictionary<string, Pane> _panes = [];
    private readonly Dictionary<DockRegion, string[]> _defaults = [];

    private bool _shuttingDown;

    // Shades where a dragged panel would land; it never takes the pointer from the drag.
    private readonly Border _dropPreview = new()
    {
        IsVisible = false,
        IsHitTestVisible = false,
        HorizontalAlignment = HorizontalAlignment.Left,
        VerticalAlignment = VerticalAlignment.Top,
        ZIndex = DropPreviewLayer,
        Classes = { "studio-dock-drop-preview" },
        Child = new TextBlock
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Classes = { "studio-dock-drop-caption" }
        }
    };

    /// <summary>The region a release of the present drag would dock into, or null while nothing is dragged or it would float.</summary>
    internal DockRegion? DropPreviewRegion { get; private set; }

    /// <summary>The element whose coordinates drops and their preview use.</summary>
    internal Visual CoordinateRoot => _grid;

    internal Rect? DropPreviewBounds => _dropPreview.IsVisible ? new( _dropPreview.Margin.Left, _dropPreview.Margin.Top, _dropPreview.Width, _dropPreview.Height ) : null;

    private void ShowDropPreview( Point point )
    {
        var size = _grid.Bounds.Size;
        if ( !new Rect( size ).Contains( point ) )
        {
            HideDropPreview();
            return;
        }

        var region = DockDropTargets.RegionAt( point, size, VisibleStrips() );
        var bounds = DockDropTargets.PreviewBounds( region, size, VisibleStrips() );
        DropPreviewRegion = region;
        _dropPreview.Margin = new( bounds.X, bounds.Y, 0, 0 );
        _dropPreview.Width = bounds.Width;
        _dropPreview.Height = bounds.Height;
        ( ( TextBlock ) _dropPreview.Child! ).Text = region switch
        {
            DockRegion.Left => UiText.DockLeft,
            DockRegion.Right => UiText.DockRight,
            _ => UiText.DockBottom
        };
        _dropPreview.IsVisible = true;
    }

    private void HideDropPreview()
    {
        DropPreviewRegion = null;
        _dropPreview.IsVisible = false;
    }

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
        Grid.SetRowSpan( _dropPreview, Math.Max( 1, _grid.RowDefinitions.Count ) );
        Grid.SetColumnSpan( _dropPreview, Math.Max( 1, _grid.ColumnDefinitions.Count ) );
        _grid.Children.Add( _dropPreview );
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
            // A docked tab says that it can be dragged, as the header of a floating panel does.
            if ( ToolTip.GetTip( tab ) is null )
            {
                ToolTip.SetTip( tab, UiText.DragToMoveThisTabDragOutsideTheWorkspace );
            }

            tab.TemplateApplied += ( _, args ) =>
            {
                if ( args.NameScope.Find( "PART_ContentPresenter" ) is Control handle )
                {
                    EnableDrag( handle, pane );
                }
            };
            if ( !WorkspaceDockingState.StartsHidden( id ) )
            {
                Dock( pane, region );
            }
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

    /// <summary>Opens a panel's docking options at a control other than its tab, such as the region header.</summary>
    public void OpenPaneMenu( string id, Control anchor ) => _panes[ id ].OriginalTab.ContextMenu?.Open( anchor );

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
                var pane = _panes[ id ];
                Dock( pane, region );
                if ( WorkspaceDockingState.StartsHidden( id ) )
                {
                    Hide( id );
                }
            }
        }
    }

    private Control Header( Pane pane )
    {
        var label = new TextBlock
        {
            Text = pane.Title,
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = new Cursor( StandardCursorType.SizeAll ),
            Classes = { "studio-dock-title" }
        };
        ToolTip.SetTip( label, UiText.DragToMoveThisTabDragOutsideTheWorkspace );
        var menuButton = new Button
        {
            Content = Glyph( "more" ),
            Classes = { "studio-dock-menu" }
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
                ShowDropPreview( current );
            }
        };
        handle.PointerReleased += ( _, e ) =>
        {
            var wasDragging = start is not null && moved;
            start = null;
            moved = false;
            _grid.Opacity = 1;
            HideDropPreview();
            e.Pointer.Capture( null );
            if ( !wasDragging )
                return;
            var point = e.GetPosition( _grid );
            if ( !new Rect( _grid.Bounds.Size ).Contains( point ) )
            {
                Float( pane );
                return;
            }
            var region = DockDropTargets.RegionAt( point, _grid.Bounds.Size, VisibleStrips() );
            Dock( pane, region, DockDropTargets.InsertionIndex( point.X, HeaderBounds( _regions[ region ] ) ) );
            e.Handled = true;
        };
        handle.PointerCaptureLost += ( _, _ ) =>
        {
            start = null;
            moved = false;
            _grid.Opacity = 1;
            HideDropPreview();
        };
    }

    /// <summary>Bounds of each visible tab strip in workspace coordinates.</summary>
    private IEnumerable<( DockRegion Region, Rect Bounds )> VisibleStrips()
    {
        foreach ( var ( region, tabs ) in _regions )
        {
            if ( tabs.IsVisible && tabs.TranslatePoint( default, _grid ) is { } origin )
            {
                yield return ( region, new Rect( origin, tabs.Bounds.Size ) );
            }
        }
    }

    /// <summary>Each tab header's text bounds in workspace coordinates, or null while it has no position.</summary>
    private IEnumerable<Rect?> HeaderBounds( TabControl tabs ) => tabs.Items
        .OfType<TabItem>()
        .Select( tab => tab.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault() is { } header && header.TranslatePoint( default, _grid ) is { } origin ? new Rect( origin, header.Bounds.Size ) : ( Rect? ) null );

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
            window.Release( pane.Content );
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
        var window = new FloatingToolWindow( pane.Title, Header( pane ), pane.Content );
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
            window.Release( pane.Content );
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
        public FloatingToolWindow? Floating { get; set; }
    }
}
