using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;

namespace BookProof.App;

internal sealed record SourceViewChoice(double FontSize,double Zoom,bool Stacked,bool Overview=false);
internal sealed class SourceViewDialog : Window
{
    internal SourceViewDialog(SourceViewChoice current)
    {
        Classes.Add("studio");Title="Code and Split preferences";Width=460;Height=410;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var names=new NameScope();NameScope.SetNameScope(this,names);
        T Field<T>(string name,T field) where T:Control {field.Name=name;names.Register(name,field);AutomationProperties.SetName(field,name);return field;}
        var font=Field("SourceFontSize",new NumericUpDown {Minimum=8,Maximum=72,Value=(decimal)current.FontSize});
        var zoom=Field("SourceZoom",new NumericUpDown {Minimum=10,Maximum=500,Value=(decimal)(current.Zoom*100)});
        var layout=Field("SourceLayout",new ComboBox {ItemsSource=new[]{"Code beside Design","Code above Design"},SelectedIndex=current.Stacked?1:0,HorizontalAlignment=HorizontalAlignment.Stretch});
        var overview=Field("SourceOverview",new CheckBox {Content="Show source overview (line map)",IsChecked=current.Overview});AutomationProperties.SetName(overview,"Show source overview");
        ToolTip.SetTip(overview,"Optional line map for this resource. Click or use arrow keys to navigate source lines without changing text.");
        var apply=Field("SourceViewApply",new Button {Content="Apply view",IsDefault=true,Classes={"studio-primary"}});var cancel=new Button {Content="Cancel",IsCancel=true};
        cancel.Click+=(_,_)=>Close();apply.Click+=(_,_)=>{if(font.Value!=null&&zoom.Value!=null)Close(new SourceViewChoice((double)font.Value.Value,(double)zoom.Value.Value/100,layout.SelectedIndex==1,overview.IsChecked==true));};
        Content=new StackPanel {Margin=new Thickness(24),Spacing=10,Children={new TextBlock {Text="Code font size · active resource"},font,new TextBlock {Text="Code scale (%) · multiplies document zoom"},zoom,new TextBlock {Text="Split layout · active book source"},layout,overview,StudioWindow.Row(cancel,apply)}};
    }
}
