using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    internal DockWorkspace? ToolDock {get;private set;}
    internal Task FloatingToolCommandTask {get;private set;}=Task.CompletedTask;
    private TabControl? _rightDockTabs;
    private bool _dockBottomCollapsed;
    private int _lastNavigatorTool,_lastBottomTool;
    private static readonly string[] NavigatorToolIds=["changes","book"];
    private static readonly string[] BottomToolIds=["correction","validation","find","pdf-alignment"];
    private void InitializeToolDocking()
    {
        var navigation=this.FindControl<TabControl>("StudioNavigator")!;var bottom=this.FindControl<TabControl>("StudioToolTabs")!;
        var navTabs=navigation.Items.OfType<TabItem>().ToArray();var bottomTabs=bottom.Items.OfType<TabItem>().ToArray();
        var inspectorContent=InspectorHost.Content;InspectorHost.Content=null;var inspector=new TabItem {Header="Inspector",Content=inspectorContent};
        var right=_rightDockTabs=new TabControl {Classes={"studio-tool-tabs"}};InspectorHost.Content=Surface(right);right.Items.Add(inspector);
        var panes=new List<(string Id,string Title,TabItem Tab,DockRegion Region)>();
        for(var index=0;index<navTabs.Length;index++)panes.Add((NavigatorToolIds[index],index==0?"Changes":"Book",navTabs[index],DockRegion.Left));
        panes.Add(("inspector","Inspector",inspector,DockRegion.Right));
        for(var index=0;index<bottomTabs.Length;index++)panes.Add((BottomToolIds[index],bottomTabs[index].Header!.ToString()!,bottomTabs[index],DockRegion.Bottom));
        ToolDock=new DockWorkspace(this,Body,new Dictionary<DockRegion,TabControl> {{DockRegion.Left,navigation},{DockRegion.Right,right},{DockRegion.Bottom,bottom}},panes.ToArray());
        ToolDock.CanModifyLayout=()=>!_closed&&!FileWriteInProgress&&!_closingDocument;
        _lastNavigatorTool=State.Mode==WorkMode.Edit?1:0;_lastBottomTool=State.Mode==WorkMode.Edit?1:0;
        ToolDock.Show(NavigatorToolIds[_lastNavigatorTool],false);ToolDock.Show("inspector",false);ToolDock.Show(BottomToolIds[_lastBottomTool],false);
        ToolDock.LayoutChanged+=UpdateDockRegions;
        ToolDock.LayoutChanging+=BeginDockReadingScope;ToolDock.LayoutMutationCompleted+=EndDockReadingScope;
        ToolDock.PinChanged+=(id,_)=>
        {
            var region=ToolDock.RegionFor(id);var pinned=ToolDock.PaneIds.Any(pane=>ToolDock.RegionFor(pane)==region&&ToolDock.IsPinned(pane));
            if(region==DockRegion.Left)State.NavigatorPinned=pinned;if(region==DockRegion.Right){State.InspectorPinned=pinned;if(pinned)State.InspectorHidden=false;}UpdateDockRegions();
        };
        ToolDock.FloatingKeyDown+=async(_,e)=>
        {
            if(e.Handled||e.KeyModifiers.HasFlag(KeyModifiers.Alt)||!(e.KeyModifiers.HasFlag(KeyModifiers.Control)||e.KeyModifiers.HasFlag(KeyModifiers.Meta)))return;
            var id=e.Key==Key.P&&e.KeyModifiers.HasFlag(KeyModifiers.Shift)?"command-search":e.Key switch {Key.S=>"save",Key.Q=>"command-search",Key.F=>"find",Key.Enter=>"apply-drafts",Key.Z=>e.KeyModifiers.HasFlag(KeyModifiers.Shift)?"redo":"undo",Key.Y=>"redo",_=>null};
            if(id==null)return;e.Handled=true;FloatingToolCommandTask=ExecuteAsync(id);await FloatingToolCommandTask;
        };
        UpdateDockRegions();StartDockScreenTracking();
    }
    private bool ToolPaneSelected(string id)=>ToolDock?.IsSelected(id)??(id=="find"&&this.FindControl<TabControl>("StudioToolTabs")!.SelectedIndex==2);
    private void SelectNavigatorTool(int index)=>SelectToolPane(NavigatorToolIds[Math.Clamp(index,0,1)],false);
    private void SelectBottomTool(int index)=>SelectToolPane(BottomToolIds[Math.Clamp(index,0,3)],false);
    private void SelectToolPane(string id,bool activate=true)
    {
        if(ToolDock==null)
        {
            var nav=Array.IndexOf(NavigatorToolIds,id);if(nav>=0)this.FindControl<TabControl>("StudioNavigator")!.SelectedIndex=nav;
            var bottom=Array.IndexOf(BottomToolIds,id);if(bottom>=0)this.FindControl<TabControl>("StudioToolTabs")!.SelectedIndex=bottom;return;
        }
        using var mutation=ToolDock.BeginLayoutChange();
        ToolDock.Show(id,activate);var region=ToolDock.RegionFor(id);
        if(activate&&!ToolDock.IsFloating(id))
        {
            if(region==DockRegion.Left)State.NavigatorPinned=true;
            else if(region==DockRegion.Right){State.InspectorHidden=false;State.InspectorPinned=true;}
            else if(region==DockRegion.Bottom)ShowBottomTools();
        }
        UpdateDockRegions();
    }
    private void UpdateDockRegions()
    {
        if(ToolDock==null||_restoringDockLayout)return;
        var selected=ToolDock.LastSelectedId;var nav=Array.IndexOf(NavigatorToolIds,selected);var tool=Array.IndexOf(BottomToolIds,selected);if(nav>=0)_lastNavigatorTool=nav;if(tool>=0)_lastBottomTool=tool;
        _rightDockTabs?.Classes.Set("studio-inspector-only-dock",ToolDock.Count(DockRegion.Right)==1&&ToolDock.RegionFor("inspector")==DockRegion.Right&&!ToolDock.IsHidden("inspector")&&!ToolDock.IsFloating("inspector"));
        var document=(Grid)DocumentHost.Content!;var hasBottom=ToolDock.Count(DockRegion.Bottom)>0;
        if(!hasBottom&&BottomHost.IsVisible){_dockBottomCollapsed=true;BottomHost.IsVisible=false;document.RowDefinitions[4].Height=new(0);document.RowDefinitions[3].Height=new(0);}
        else if(hasBottom&&_dockBottomCollapsed){_dockBottomCollapsed=false;ShowBottomTools();}
        foreach(var id in ToolDock.PaneIds)if(ToolDock.FloatingWindow(id) is {} window)window.IsEnabled=!FileWriteInProgress;
        ApplyResponsiveWorkspace();CaptureToolDockState();
        if(!_rendering&&!_closed&&ToolPaneSelected("find"))QueueFind();
    }
    internal async Task ChangeToolDockAsync(string action,string id)
    {
        if(ToolDock==null||FileWriteInProgress)return;
        if(id=="correction"&&action!="hide"&&State.Mode!=WorkMode.Compare){SetWorkMode(WorkMode.Compare);await RefreshLiveAsync();}
        CaptureWorkspaceReading();
        switch(action){case "left":ToolDock.Dock(id,DockRegion.Left);break;case "right":ToolDock.Dock(id,DockRegion.Right);break;case "bottom":ToolDock.Dock(id,DockRegion.Bottom);break;case "float":ToolDock.Float(id);break;case "hide":ToolDock.Hide(id);break;case "pin":ToolDock.Pin(id,!ToolDock.IsPinned(id));break;case "show":SelectToolPane(id);break;}
        if(id=="inspector"&&action=="hide"&&ToolDock.RegionFor(id)==DockRegion.Right&&ToolDock.Count(DockRegion.Right)==0){State.InspectorHidden=true;State.InspectorPinned=false;}
        UpdateDockRegions();GlobalStatus.Text=id+" panel · "+action;
    }
    private IEnumerable<CommandDefinition> ToolDockCommandDefinitions()
    {
        foreach(var id in ToolDock?.PaneIds??[])
            foreach(var action in new[]{"show","left","right","bottom","float","pin","hide"})
            {
                var verb=action is "left" or "right" or "bottom"?"Dock "+action:char.ToUpperInvariant(action[0])+action[1..];
                yield return new("tool:"+action+":"+id,verb+" "+id.Replace('-',' ')+" panel","Panels");
            }
    }

    private void OpenToolDockOptions()
    {
        if(ToolDock==null)return;var menu=new ContextMenu();
        foreach(var id in ToolDock.PaneIds)
        {
            var parent=new MenuItem {Header=id switch {"pdf-alignment"=>"PDF alignment",_=>char.ToUpperInvariant(id[0])+id[1..]}};
            foreach(var action in new[]{"show","left","right","bottom","float","pin","hide"})
            {var item=new MenuItem {Header=action=="pin"?ToolDock.IsPinned(id)?"Unpin":"Pin":char.ToUpperInvariant(action[0])+action[1..]};item.Click+=async(_,_)=>await ChangeToolDockAsync(action,id);parent.Items.Add(item);}menu.Items.Add(parent);
        }
        Control anchor=Commands["tool-docking"].OfType<Button>().First();if(TopLevel.GetTopLevel(anchor)==null)anchor=GlobalStatus;anchor.ContextMenu=menu;menu.Open(anchor);
    }
}
