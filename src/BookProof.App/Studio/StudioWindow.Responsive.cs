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
        ApplyPanel(LeftHost,0,1,width<1080&&!State.NavigatorPinned,ref _navigatorPanelWidth);
        ApplyPanel(InspectorHost,4,3,State.InspectorHidden||(width<1280||triple)&&!State.InspectorPinned,ref _inspectorPanelWidth);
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
