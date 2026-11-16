using Avalonia.Controls;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private GridLength _navigatorPanelWidth=new(260),_inspectorPanelWidth=new(250);

    private void ApplyResponsiveWorkspace()
    {
        var width=ClientSize.Width>0?ClientSize.Width:Width;
        var triple=State.Mode==WorkMode.Compare&&State.ThreeWay;
        var hideNavigator=ToolDock?.Count(DockRegion.Left)==0||width<1080&&!State.NavigatorPinned;var hideInspector=ToolDock?.Count(DockRegion.Right)==0||State.InspectorHidden||(width<1280||triple)&&!State.InspectorPinned;
        ConstrainPanelWidths(width,hideNavigator,hideInspector);
        ApplyPanel(LeftHost,0,1,hideNavigator,ref _navigatorPanelWidth);
        ApplyPanel(InspectorHost,4,3,hideInspector,ref _inspectorPanelWidth);
    }

    private void ConstrainPanelWidths(double width,bool hideNavigator,bool hideInspector)
    {
        var left=hideNavigator?0:Body.ColumnDefinitions[0].Width.Value>0?Body.ColumnDefinitions[0].Width.Value:_navigatorPanelWidth.Value;
        var right=hideInspector?0:Body.ColumnDefinitions[4].Width.Value>0?Body.ColumnDefinitions[4].Width.Value:_inspectorPanelWidth.Value;
        var budget=Math.Max(340,width-502);if(left+right<=budget)return;var minimum=(left>0?160:0)+(right>0?180:0);var extra=Math.Max(0,budget-minimum);var requested=Math.Max(0,left-160)+Math.Max(0,right-180);
        double Fit(double value,double min)=>min+(requested>0?extra*Math.Max(0,value-min)/requested:0);
        if(left>0){_navigatorPanelWidth=new(Fit(left,160));Body.ColumnDefinitions[0].Width=_navigatorPanelWidth;}
        if(right>0){_inspectorPanelWidth=new(Fit(right,180));Body.ColumnDefinitions[4].Width=_inspectorPanelWidth;}
    }

    private void ApplyPanel(Control panel,int column,int gutter,bool hide,ref GridLength remembered)
    {
        var definition=Body.ColumnDefinitions[column];
        if(hide&&definition.Width.Value>0){remembered=definition.Width;definition.Width=new(0);}
        else if(!hide&&definition.Width.Value==0)definition.Width=remembered;
        panel.IsVisible=!hide&&definition.Width.Value>0;
        Body.ColumnDefinitions[gutter].Width=new(panel.IsVisible?5:0);
        foreach(var divider in Body.Children.OfType<GridSplitter>().Where(s=>Grid.GetColumn(s)==gutter))divider.IsVisible=panel.IsVisible;
    }

    private void RestoreAutomaticPanels()
    {
        State.NavigatorPinned=State.InspectorPinned=State.InspectorHidden=false;
        ApplyResponsiveWorkspace();
        GlobalStatus.Text="Automatic panel layout restored · use Panels or Search commands to reveal a tool";
    }
}
