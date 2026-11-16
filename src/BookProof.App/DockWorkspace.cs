using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using BookProof.Core;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace BookProof.App;

public enum DockRegion { Left, Center, Right, Bottom }

/// <summary>A tabbed native workspace. Content instances survive moving, hiding and floating.</summary>
public sealed partial class DockWorkspace
{
    private readonly Window _owner;
    private readonly Grid _grid = new() { ColumnDefinitions = new("240,5,*,5,*"), RowDefinitions = new("*,5,190") };
    private readonly Dictionary<DockRegion, TabControl> _regions = [];
    private readonly Dictionary<string, Pane> _panes = [];
    private readonly Dictionary<DockRegion, string[]> _defaults = [];
    private readonly string _layoutPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), "BookProof", "workspace.json");
    private bool _shuttingDown;
    private readonly bool _externalRegions;
    public event Action? LayoutChanging;
    public event Action? LayoutMutationCompleted;
    public event Action? LayoutChanged;
    public event Action<string,bool>? PinChanged;
    public Func<bool>? CanModifyLayout {get;set;}
    public Control ContentFor(string id)=>_panes[id].Content;
    public string? LastSelectedId {get;private set;}
    public IEnumerable<string> PaneIds=>_panes.Keys;
    public DockRegion RegionFor(string id)=>_panes[id].Region;
    public bool IsPinned(string id)=>_panes[id].Pinned;
    public bool IsFloating(string id)=>_panes[id].Floating!=null;
    public bool IsHidden(string id)=>_panes[id].Tab==null&&_panes[id].Floating==null;
    public Window? FloatingWindow(string id)=>_panes[id].Floating;
    public bool IsSelected(string id)=>_panes[id].Floating?.IsVisible==true||_panes[id].Tab!=null&&_regions[_panes[id].Region].SelectedItem==_panes[id].Tab;
    public string? SelectedId(DockRegion region)=>_regions.GetValueOrDefault(region)?.SelectedItem is TabItem tab?tab.Tag as string:null;
    public int Count(DockRegion region)=>_regions.GetValueOrDefault(region)?.Items.OfType<TabItem>().Count(tab=>tab.IsVisible)??0;
    public event EventHandler<KeyEventArgs>? FloatingKeyDown;

    public DockWorkspace(Window owner, Grid container, params (string Id, string Title, Control Content, DockRegion Region)[] panes)
    {
        _owner = owner;AttachClosingIntent();
        container.Children.Clear();
        container.Children.Add(_grid);
        foreach (var region in Enum.GetValues<DockRegion>())
        {
            var tabs = new TabControl { Margin = new Thickness(0), MinWidth = 0, MinHeight = 0 };
            _regions[region] = tabs;
            Grid.SetColumn(tabs, region switch { DockRegion.Left => 0, DockRegion.Right => 4, _ => 2 });
            if (region == DockRegion.Bottom) { Grid.SetRow(tabs, 2); Grid.SetColumn(tabs, 0); Grid.SetColumnSpan(tabs, 5); }
            _grid.Children.Add(tabs);
            _defaults[region] = panes.Where(p => p.Region == region).Select(p => p.Id).ToArray();
            _logicalOrder[region]=_defaults[region].ToList();
        }
        AddSplitter(1, 0, false); AddSplitter(3, 0, false); AddSplitter(0, 1, true);
        foreach (var (id, title, content, region) in panes)
        {
            var pane = new Pane(id, title, content, region);
            _panes.Add(id, pane);
            Dock(pane, region);
        }
        foreach (var tabs in _regions.Values) if (tabs.ItemCount > 0) tabs.SelectedIndex = 0;
        owner.Opened += (_, _) => LoadLayout();
        owner.Closed += (_, _) =>
        {
            SaveLayout();
            _shuttingDown = true;
            foreach (var pane in _panes.Values) pane.Floating?.Close();
        };
    }

    public DockWorkspace(Window owner,Grid coordinateRoot,IReadOnlyDictionary<DockRegion,TabControl> regions,params (string Id,string Title,TabItem Tab,DockRegion Region)[] panes)
    {
        _owner=owner;_grid=coordinateRoot;_externalRegions=true;AttachClosingIntent();
        foreach(var (region,tabs) in regions){_regions[region]=tabs;_defaults[region]=panes.Where(pane=>pane.Region==region).Select(pane=>pane.Id).ToArray();_logicalOrder[region]=_defaults[region].ToList();tabs.SelectionChanged+=(_,args)=>{if(!ReferenceEquals(args.Source,tabs))return;LastSelectedId=(tabs.SelectedItem as TabItem)?.Tag as string;NotifyLayoutChanged();};}
        foreach(var (id,title,tab,region) in panes)
        {
            if(tab.Content is not Control content)throw new ArgumentException("Docked tools require control content.");tab.Content=null;_regions[region].Items.Remove(tab);
            var pane=new Pane(id,title,content,region) {OriginalTab=tab};_panes.Add(id,pane);
            tab.ContextMenu=PaneContextMenu(pane);tab.TemplateApplied+=(_,args)=>{if(args.NameScope.Find("PART_ContentPresenter") is Control handle)EnableDrag(handle,pane);};
            Dock(pane,region);
        }
        owner.Closed+=(_,_)=>{_shuttingDown=true;foreach(var pane in _panes.Values)pane.Floating?.Close();};
    }
    public void Dock(string id,DockRegion region){if(_regions.ContainsKey(region))Dock(_panes[id],region);}
    public void Float(string id)=>Float(_panes[id]);
    public void Hide(string id){if(CanModifyLayout?.Invoke()==false)return;using var mutation=BeginLayoutChange();Detach(_panes[id]);UpdateRegions();}
    public void Pin(string id,bool pinned){if(CanModifyLayout?.Invoke()==false)return;using var mutation=BeginLayoutChange();_panes[id].Pinned=pinned;PinChanged?.Invoke(id,pinned);UpdateRegions();}
    private ContextMenu PaneContextMenu(Pane pane)
    {
        var menu=new ContextMenu();
        foreach(var region in _regions.Keys){var item=new MenuItem {Header="Dock "+region.ToString().ToLowerInvariant()};item.Click+=(_,_)=>Dock(pane,region);menu.Items.Add(item);}
        var floating=new MenuItem {Header="Float in separate window"};floating.Click+=(_,_)=>Float(pane);menu.Items.Add(floating);
        var pin=new MenuItem {Header="Pin panel",ToggleType=MenuItemToggleType.CheckBox};pin.Click+=(_,_)=>Pin(pane.Id,!pane.Pinned);menu.Items.Add(pin);
        var hide=new MenuItem {Header="Hide panel"};hide.Click+=(_,_)=>Hide(pane.Id);menu.Items.Add(hide);
        menu.Opening+=(_,_)=>{pin.IsChecked=pane.Pinned;foreach(var item in menu.Items.OfType<MenuItem>())item.IsEnabled=CanModifyLayout?.Invoke()!=false;};return menu;
    }

    private void AttachClosingIntent()
    {
        _owner.Closing+=(_,args)=>
        {
            _shuttingDown=!args.Cancel;
            Avalonia.Threading.Dispatcher.UIThread.Post(()=>{if(_owner.IsVisible)_shuttingDown=false;});
        };
    }

    private void AddSplitter(int column, int row, bool horizontal)
    {
        var splitter = new GridSplitter { Background = Brushes.Transparent, ResizeDirection = horizontal ? GridResizeDirection.Rows : GridResizeDirection.Columns };
        Grid.SetColumn(splitter, column); Grid.SetRow(splitter, row);
        if (horizontal) Grid.SetColumnSpan(splitter, 5);
        _grid.Children.Add(splitter);
    }

    public void Show(string id,bool activate=true)
    {
        if(CanModifyLayout?.Invoke()==false)return;
        var pane = _panes[id];LastSelectedId=id;
        if (pane.Floating != null) { if(activate)pane.Floating.Activate(); return; }
        if (pane.Tab == null) Dock(pane, pane.Region);
        _regions[pane.Region].SelectedItem = pane.Tab;
    }

    public void Reset()
    {
        foreach(var (region,ids) in _defaults)_logicalOrder[region]=ids.ToList();
        if(_externalRegions){foreach(var (region,ids) in _defaults)foreach(var id in ids)Dock(_panes[id],region);return;}
        _grid.ColumnDefinitions[0].Width = new GridLength(240);
        _grid.ColumnDefinitions[2].Width = new GridLength(1, GridUnitType.Star);
        _grid.ColumnDefinitions[4].Width = new GridLength(1, GridUnitType.Star);
        _grid.RowDefinitions[2].Height = new GridLength(190);
        foreach (var (region, ids) in _defaults)
            foreach (var id in ids) Dock(_panes[id], region);
        foreach (var tabs in _regions.Values) if (tabs.ItemCount > 0) tabs.SelectedIndex = 0;
        UpdateRegions();
    }

    private Control Header(Pane pane, bool floating = false)
    {
        var label = new TextBlock { Text = pane.Title, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Cursor = new Cursor(StandardCursorType.SizeAll), Margin = new Thickness(0, 0, 6, 0) };
        ToolTip.SetTip(label, "Drag to move this tab; drag outside the workspace to float.");
        var menuButton = new Button { Content = "⋯", FontSize = 14, Padding = new Thickness(5, 0), MinHeight = 20, Background = Brushes.Transparent };
        ToolTip.SetTip(menuButton, "Move, float or hide panel");
        var menu = new MenuFlyout();
        AutomationProperties.SetName(menuButton,"Panel options for "+pane.Title);
        foreach (var region in _regions.Keys)
        {
            var item = new MenuItem { Header = "Dock " + region.ToString().ToLowerInvariant() };
            item.Click += (_, _) => Dock(pane, region);
            menu.Items.Add(item);
        }
        if (!floating)
        {
            var item = new MenuItem { Header = "Float in separate window" };
            item.Click += (_, _) => Float(pane);
            menu.Items.Add(item);
        }
        var hide = new MenuItem { Header = "Hide panel (reopen from View)" };
        hide.Click += (_, _) => Hide(pane.Id);
        menu.Items.Add(hide);
        menuButton.Flyout = menu;
        var header = new StackPanel { Orientation = Orientation.Horizontal, Children = { label, menuButton } };
        if (!floating) EnableDrag(label, pane);
        return header;
    }

    private void EnableDrag(Control handle, Pane pane)
    {
        Point? start = null;
        var moved = false;
        handle.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(handle).Properties.IsLeftButtonPressed) return;
            start = e.GetPosition(_grid); moved = false;
            e.Pointer.Capture(handle);
            if (pane.Tab != null) _regions[pane.Region].SelectedItem = pane.Tab;
            e.Handled = true;
        };
        handle.PointerMoved += (_, e) =>
        {
            if (start is not { } p) return;
            var current = e.GetPosition(_grid);
            moved |= Math.Abs(current.X - p.X) + Math.Abs(current.Y - p.Y) > 8;
            if (moved) _grid.Opacity = .85;
        };
        handle.PointerReleased += (_, e) =>
        {
            var wasDragging = start != null && moved;
            start = null; moved = false; _grid.Opacity = 1; e.Pointer.Capture(null);
            if (!wasDragging) return;
            var point = e.GetPosition(_grid);
            if (!new Rect(_grid.Bounds.Size).Contains(point)) { Float(pane); return; }
            var region = RegionAt(point);
            var target = _regions[region];
            var index = target.Items.OfType<TabItem>().TakeWhile(tab =>
            {
                var header = tab.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault();
                var origin = header?.TranslatePoint(default, _grid);
                return origin == null || point.X > origin.Value.X + header!.Bounds.Width / 2;
            }).Count();
            Dock(pane, region, index);
            e.Handled = true;
        };
        handle.PointerCaptureLost += (_, _) => { start = null; moved = false; _grid.Opacity = 1; };
    }

    private DockRegion RegionAt(Point point)
    {
        foreach (var (region, tabs) in _regions)
        {
            var origin = tabs.TranslatePoint(default, _grid);
            if (tabs.IsVisible && origin != null && new Rect(origin.Value, tabs.Bounds.Size).Contains(point)) return region;
        }
        if (point.Y > _grid.Bounds.Height * .8) return DockRegion.Bottom;
        if (point.X < _grid.Bounds.Width * .2) return DockRegion.Left;
        if (point.X > _grid.Bounds.Width * .7) return DockRegion.Right;
        return _regions.ContainsKey(DockRegion.Center)?DockRegion.Center:DockRegion.Bottom;
    }

    private void Detach(Pane pane)
    {
        if (pane.Tab != null)
        {
            pane.Tab.Content = null;
            _regions[pane.Region].Items.Remove(pane.Tab);
            pane.Tab = null;
        }
        if (pane.Floating != null)
        {
            var window = pane.Floating;
            pane.Bounds=CaptureBounds(window);pane.Floating = null;
            if (window.Content is DockPanel panel) panel.Children.Remove(pane.Content);
            window.Content = null; window.Close();
        }
    }

    private void Dock(Pane pane,DockRegion region,int? index=null)
    {
        if(CanModifyLayout?.Invoke()==false||!_regions.ContainsKey(region))return;
        using var mutation=BeginLayoutChange();
        var order=LogicalOrderFor(region);var visible=_regions[region].Items.OfType<TabItem>().Where(tab=>tab!=pane.Tab).ToArray();
        if(index.HasValue&&pane.Region==region&&pane.Tab!=null&&_regions[region].Items.IndexOf(pane.Tab)<index.Value)index--;
        if(pane.Region!=region||index.HasValue||!order.Contains(pane.Id))
        {
            LogicalOrderFor(pane.Region).Remove(pane.Id);var before=index is {} requested?visible.ElementAtOrDefault(Math.Clamp(requested,0,visible.Length))?.Tag as string:null;
            var position=before==null?order.Count:Math.Max(0,order.IndexOf(before));order.Insert(position,pane.Id);
        }
        Detach(pane);pane.Region=region;
        pane.Tab=pane.OriginalTab??new TabItem {Header=Header(pane),HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};pane.Tab.Content=pane.Content;pane.Tab.Tag=pane.Id;
        var tabs=_regions[region];var slot=order.TakeWhile(id=>id!=pane.Id).Count(id=>_panes.TryGetValue(id,out var other)&&other.Tab!=null&&other.Region==region);tabs.Items.Insert(Math.Clamp(slot,0,tabs.ItemCount),pane.Tab);tabs.SelectedItem=pane.Tab;pane.ReturnIndex=order.IndexOf(pane.Id);UpdateRegions();
    }

    private void Float(Pane pane)
    {
        if(CanModifyLayout?.Invoke()==false)return;
        if(pane.Floating is {} existing){existing.Activate();return;}
        using var mutation=BeginLayoutChange();
        if(pane.Tab!=null)pane.ReturnIndex=LogicalOrderFor(pane.Region).IndexOf(pane.Id);
        Detach(pane);
        var window = new Window { Title = pane.Title + " · BookProof", Width = 850, Height = 650, MinWidth = 340, MinHeight = 250, WindowStartupLocation = WindowStartupLocation.CenterOwner, Classes={"studio"} };
        var panel = new DockPanel();
        var header = new Border { Child = Header(pane, true), Padding = new Thickness(10, 6), Classes={"studio-source"} };
        DockPanel.SetDock(header, Avalonia.Controls.Dock.Top);
        panel.Children.Add(header); panel.Children.Add(pane.Content);
        window.Content = panel; pane.Floating = window;
        window.Activated+=(_,_)=>{LastSelectedId=pane.Id;NotifyLayoutChanged();};
        window.KeyDown += (sender, e) => FloatingKeyDown?.Invoke(sender, e);
        window.Closing += (_, args) =>
        {
            if (_shuttingDown || pane.Floating != window) return;
            if(CanModifyLayout?.Invoke()==false){args.Cancel=true;return;}
            pane.Bounds=CaptureBounds(window);pane.Floating = null;
            panel.Children.Remove(pane.Content); window.Content = null;
            Dock(pane, pane.Region);
        };
        PlaceFloatingWindow(window,pane.Bounds);
        window.Show(_owner);
        UpdateRegions();
    }

    private void UpdateRegions()
    {
        foreach (var (region, tabs) in _regions) tabs.IsVisible = tabs.ItemCount > 0;
        if(_externalRegions){NotifyLayoutChanged();return;}
        SetColumn(0, DockRegion.Left, new GridLength(240));
        SetColumn(4, DockRegion.Right, new GridLength(1, GridUnitType.Star));
        SetColumn(2, DockRegion.Center, new GridLength(1, GridUnitType.Star));
        _grid.ColumnDefinitions[1].Width = new GridLength(_regions[DockRegion.Left].ItemCount > 0 ? 5 : 0);
        _grid.ColumnDefinitions[3].Width = new GridLength(_regions[DockRegion.Right].ItemCount > 0 ? 5 : 0);
        var bottom = _regions[DockRegion.Bottom].ItemCount > 0;
        _grid.RowDefinitions[1].Height = new GridLength(bottom ? 5 : 0);
        if (!bottom) _grid.RowDefinitions[2].Height = new GridLength(0);
        else if (_grid.RowDefinitions[2].Height.Value == 0) _grid.RowDefinitions[2].Height = new GridLength(190);
        void SetColumn(int index, DockRegion region, GridLength fallback)
        {
            if (_regions[region].ItemCount == 0) _grid.ColumnDefinitions[index].Width = new GridLength(0);
            else if (_grid.ColumnDefinitions[index].Width.Value == 0) _grid.ColumnDefinitions[index].Width = fallback;
        }
    }

    private void SaveLayout()
    {
        try
        {
            var layout = new LayoutState(_regions.ToDictionary(p => p.Key, p => p.Value.Items.OfType<TabItem>().Select(t => _panes.Values.Single(x => x.Tab == t).Id).ToArray()),
                _panes.Values.Where(p => p.Floating != null).Select(p => p.Id).ToArray(),
                _grid.ColumnDefinitions[0].Width.ToString(), _grid.ColumnDefinitions[2].Width.ToString(), _grid.ColumnDefinitions[4].Width.ToString(), _grid.RowDefinitions[2].Height.ToString());
            Directory.CreateDirectory(Path.GetDirectoryName(_layoutPath)!);
            File.WriteAllText(_layoutPath, JsonSerializer.Serialize(layout));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* Layout storage must not block closing a book. */ }
    }

    private void LoadLayout()
    {
        if (!File.Exists(_layoutPath)) return;
        try
        {
            var layout = JsonSerializer.Deserialize<LayoutState>(File.ReadAllText(_layoutPath)) ?? throw new InvalidDataException("Invalid layout");
            var allIds = layout.Regions.Values.SelectMany(x => x).Concat(layout.Floating).ToList();
            if (allIds.Distinct().Count() != allIds.Count || allIds.Any(id => !_panes.ContainsKey(id))) return;
            var left = GridLength.Parse(layout.Left); var center = GridLength.Parse(layout.Center); var right = GridLength.Parse(layout.Right); var bottom = GridLength.Parse(layout.Bottom);
            foreach (var pane in _panes.Values) Detach(pane);
            foreach (var (region, ids) in layout.Regions)
                foreach (var id in ids) Dock(_panes[id], region);
            _grid.ColumnDefinitions[0].Width = left; _grid.ColumnDefinitions[2].Width = center; _grid.ColumnDefinitions[4].Width = right; _grid.RowDefinitions[2].Height = bottom;
            foreach (var id in layout.Floating) Float(_panes[id]);
            foreach (var tabs in _regions.Values) if (tabs.ItemCount > 0) tabs.SelectedIndex = 0;
            UpdateRegions();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or FormatException or ArgumentException) { Reset(); }
    }

    private sealed class Pane(string id, string title, Control content, DockRegion region)
    {
        public string Id { get; } = id;
        public string Title { get; } = title;
        public Control Content { get; } = content;
        public DockRegion Region { get; set; } = region;
        public FloatingToolBounds? Bounds {get;set;}
        public int ReturnIndex {get;set;}
        public bool Pinned {get;set;}
        public TabItem? OriginalTab {get;init;}
        public TabItem? Tab { get; set; }
        public Window? Floating { get; set; }
    }
    private sealed record LayoutState(Dictionary<DockRegion, string[]> Regions, string[] Floating, string Left, string Center, string Right, string Bottom);
}
