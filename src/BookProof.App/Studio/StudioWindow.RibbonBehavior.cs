using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private void AttachRibbonActions()
    {
        Ribbon.SelectionChanged+=(_,_)=>{State.RibbonTab=Ribbon.SelectedIndex;SetRibbonCollapsed(false);};
        Ribbon.AddHandler(PointerPressedEvent,(_,e)=>
        {
            var header=(e.Source as Visual)?.GetSelfAndVisualAncestors().OfType<TabItem>().FirstOrDefault(t=>Ribbon.Items.Contains(t));
            if(header==null)return;
            SetRibbonCollapsed(e.ClickCount==2?!State.RibbonCollapsed:false);
            if(e.ClickCount==2)e.Handled=true;
        },RoutingStrategies.Tunnel,true);
        AddHandler(KeyDownEvent,(_,e)=>
        {
            if(e.Key!=Key.F1||!e.KeyModifiers.HasFlag(KeyModifiers.Control)&&!e.KeyModifiers.HasFlag(KeyModifiers.Meta))return;
            e.Handled=true;SetRibbonCollapsed(!State.RibbonCollapsed);
        },RoutingStrategies.Tunnel,true);
        SetRibbonCollapsed(State.RibbonCollapsed);
    }

    private void SetRibbonCollapsed(bool collapsed)
    {
        State.RibbonCollapsed=collapsed;Ribbon.Classes.Set("collapsed",collapsed);
        var label=collapsed?"Expand ribbon":"Collapse ribbon";
        foreach(var button in (Commands.GetValueOrDefault("collapse-ribbon")??[]).OfType<Button>())
        {
            var icon=Glyph("chevron-down");if(!collapsed)icon.RenderTransform=new RotateTransform(180);
            button.Content=button.Classes.Contains("studio-ribbon-toggle")?icon:Row(icon,Text(label));
            AutomationProperties.SetName(button,label);ToolTip.SetTip(button,label+" (Ctrl+F1)");
        }
    }
}
