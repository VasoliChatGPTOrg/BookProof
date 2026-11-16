using Avalonia;
using Avalonia.Controls;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private bool _restoringToolLayout;
    private WorkspaceToolLayout CaptureToolLayout()
    {
        var editor=(Grid)DocumentHost.Content!;
        double Width(int column,GridLength remembered,double fallback)=>Body.ColumnDefinitions[column].Width.Value>0?Body.ColumnDefinitions[column].Width.Value:remembered.IsAbsolute?remembered.Value:fallback;
        var result=WorkspaceToolLayout.Normalize(new() {NavigatorWidth=Width(0,_navigatorPanelWidth,260),InspectorWidth=Width(4,_inspectorPanelWidth,250),BottomHeight=editor.RowDefinitions[4].Height.Value>0?editor.RowDefinitions[4].Height.Value:State.ToolLayout?.BottomHeight??150,BottomVisible=BottomHost.IsVisible,
            NavigatorTab=ToolDock==null?this.FindControl<TabControl>("StudioNavigator")!.SelectedIndex:_lastNavigatorTool,InspectorTab=this.FindControl<TabControl>("StudioInspectorTabs")!.SelectedIndex,ToolTab=ToolDock==null?this.FindControl<TabControl>("StudioToolTabs")!.SelectedIndex:_lastBottomTool});
        if(!_restoringToolLayout)State.ToolLayout=result;return result;
    }
    private void ApplyToolLayout(WorkspaceToolLayout? saved)
    {
        var tools=WorkspaceToolLayout.Normalize(saved??new() {NavigatorTab=State.Mode==WorkMode.Edit?1:0,ToolTab=State.Mode==WorkMode.Edit?1:0});State.ToolLayout=tools;
        _navigatorPanelWidth=new(tools.NavigatorWidth);_inspectorPanelWidth=new(tools.InspectorWidth);Body.ColumnDefinitions[0].Width=_navigatorPanelWidth;Body.ColumnDefinitions[4].Width=_inspectorPanelWidth;
        SelectNavigatorTool(tools.NavigatorTab);this.FindControl<TabControl>("StudioInspectorTabs")!.SelectedIndex=tools.InspectorTab;SelectBottomTool(State.Mode==WorkMode.Edit&&tools.ToolTab==0?1:tools.ToolTab);
        var editor=(Grid)DocumentHost.Content!;BottomHost.IsVisible=tools.BottomVisible;editor.RowDefinitions[4].Height=new(tools.BottomVisible?tools.BottomHeight:0);editor.RowDefinitions[3].Height=new(tools.BottomVisible?5:0);foreach(var splitter in editor.Children.OfType<GridSplitter>().Where(splitter=>Grid.GetRow(splitter)==3))splitter.IsVisible=tools.BottomVisible;
        ApplyResponsiveWorkspace();UpdateLayout();
    }
    private void ShowBottomTools()
    {
        var editor=(Grid)DocumentHost.Content!;BottomHost.IsVisible=true;if(editor.RowDefinitions[4].Height.Value<90)editor.RowDefinitions[4].Height=new(State.ToolLayout?.BottomHeight??150);editor.RowDefinitions[3].Height=new(5);
        foreach(var splitter in editor.Children.OfType<GridSplitter>().Where(splitter=>Grid.GetRow(splitter)==3))splitter.IsVisible=true;
    }
    private string? WorkspaceLayoutUnavailable(string command)
    {
        if(command=="layout-edit")return Session.Project.After==null?"Open a revision EPUB for the Edit layout.":null;
        if(command=="layout-pdf")return Session.Project.Before==null||Session.Project.After==null||Session.Project.PdfBytes==null?"Open original, revision and PDF sources for the PDF 3-way layout.":null;
        if(command is "layout-compare" or "layout-save")return Session.Project.Before==null&&Session.Project.After==null?"Open a book source before using or saving a workspace layout.":null;
        return null;
    }
    private WorkspaceLayoutPreset CaptureLayoutPreset()
    {
        var preset=new WorkspaceLayoutPreset {Docking=ToolDock?.CaptureProjectState(),NavigatorPinned=State.NavigatorPinned,InspectorPinned=State.InspectorPinned,InspectorHidden=State.InspectorHidden,RibbonCollapsed=State.RibbonCollapsed,RibbonTab=Ribbon.SelectedIndex,TwoWayWeights=State.SourcePaneWeights(2).ToList(),ThreeWayWeights=State.SourcePaneWeights(3).ToList(),Tools=CaptureToolLayout()};
        foreach(var side in Enum.GetValues<BookSide>())if(Session.BookFor(side) is {} book&&State.ResourceFor(side,book) is {} path)
        {var view=State.ViewFor(side,path);preset.Sources[side]=new() {Editor=view.Editor??EditorView.Design,Stacked=State.StackedSplits.GetValueOrDefault(side),SplitRatio=view.SplitRatio};}
        return WorkspaceLayouts.Normalize(preset,WorkspaceLayouts.Current(State));
    }
    private async Task ChangeWorkspaceLayoutAsync(string command)
    {
        if(WorkspaceLayoutUnavailable(command) is {} reason){GlobalStatus.Text=reason;return;}
        CaptureWorkspaceReading();CancelSynchronization();ActiveSourceCompletion?.Close();var current=WorkspaceLayouts.Current(State);
        if(command=="layout-save")
        {State.LayoutPresets[current]=CaptureLayoutPreset();Session.Touch();GlobalStatus.Text=LayoutTitle(current)+" layout stored in this project · Save project to persist it";return;}
        var kind=command switch {"layout-edit"=>WorkspaceLayoutKind.Edit,"layout-pdf"=>WorkspaceLayoutKind.PdfCompare,"layout-compare"=>WorkspaceLayoutKind.Compare,_=>current};
        if(command=="layout-reset"&&(kind==WorkspaceLayoutKind.Edit&&Session.Project.After==null||kind==WorkspaceLayoutKind.PdfCompare&&WorkspaceLayoutUnavailable("layout-pdf")!=null))kind=WorkspaceLayoutKind.Compare;
        var custom=command!="layout-reset"&&State.LayoutPresets.TryGetValue(kind,out _);var preset=custom?WorkspaceLayouts.Normalize(State.LayoutPresets[kind],kind):WorkspaceLayouts.Default(kind);
        _restoringToolLayout=true;
        try
        {
            _pdfFocused=false;State.ThreeWay=kind==WorkspaceLayoutKind.PdfCompare;SetWorkMode(kind==WorkspaceLayoutKind.Edit?WorkMode.Edit:WorkMode.Compare);
            State.NavigatorPinned=preset.NavigatorPinned;State.InspectorPinned=preset.InspectorPinned;State.InspectorHidden=preset.InspectorHidden;State.TwoWayPaneWeights=[..preset.TwoWayWeights];State.ThreeWayPaneWeights=[..preset.ThreeWayWeights];RestoreToolDockState(preset.Docking);
            foreach(var (side,source) in preset.Sources)if(Session.BookFor(side) is {} book&&State.ResourceFor(side,book) is {} path)
            {var view=State.ViewFor(side,path);view.Editor=book.AllDocuments.Any(item=>item.Path==path)?source.Editor:EditorView.Code;view.SplitRatio=source.SplitRatio;State.StackedSplits[side]=source.Stacked;}
            if(State.ActivePath is {} active)State.Editor=State.ViewFor(State.ActiveSide,active).Editor??EditorView.Design;
            _focusRestoredDocument=true;await RefreshLiveAsync(false);ApplyToolLayout(preset.Tools);ToolDock?.RestoreProjectSelections(preset.Docking);RestoreDockReading();Ribbon.SelectedIndex=preset.RibbonTab;SetRibbonCollapsed(preset.RibbonCollapsed);
        }
        finally{_restoringToolLayout=false;}
        GlobalStatus.Text=command=="layout-reset"?LayoutTitle(kind)+" default layout restored · saved slots retained":LayoutTitle(kind)+(custom?" saved":" default")+" layout loaded · drafts and reading positions retained";
    }
    private static string LayoutTitle(WorkspaceLayoutKind kind)=>kind switch {WorkspaceLayoutKind.Edit=>"Edit",WorkspaceLayoutKind.PdfCompare=>"PDF 3-way",_=>"Compare"};
}
