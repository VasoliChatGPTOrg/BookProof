using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Media;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private static TextBlock ChromeText(string value,string? kind=null,double maxWidth=double.PositiveInfinity)
    {
        var text=Text(value,kind);text.TextTrimming=TextTrimming.CharacterEllipsis;text.TextWrapping=TextWrapping.NoWrap;text.MaxLines=1;text.MinWidth=0;text.MaxWidth=maxWidth;text.ClipToBounds=true;
        text.PropertyChanged+=(_,e)=>{if(e.Property==TextBlock.TextProperty){ToolTip.SetTip(text,text.Text);AutomationProperties.SetName(text,text.Text??"");}};
        SetChromeText(text,value);return text;
    }
    private static void SetChromeText(TextBlock text,string value)
    {text.Text=value;ToolTip.SetTip(text,value);AutomationProperties.SetName(text,value);}
    private TabItem DocumentTab(BookSide side,string path)
    {
        var tab=new TabItem {Classes={"studio-document-tab"},Header=ChromeText(System.IO.Path.GetFileName(path),maxWidth:190),MaxWidth=230,Tag=new DocumentLocation(side,path)};
        var label=$"{side} · {path}";ToolTip.SetTip(tab,label);AutomationProperties.SetName(tab,label);UpdateDocumentTabState(tab);AttachDocumentTab(tab,new(side,path));return tab;
    }
    private static IDataTemplate TreeChromeHeader(TreeView tree,int depth)=>new FuncDataTemplate<string>((value,_)=>
    {
        var label=ChromeText(value??"");
        label.Bind(TextBlock.MaxWidthProperty,new Binding("Bounds.Width") {Source=tree,Converter=new FuncValueConverter<double,double>(width=>Math.Max(24,width-32-depth*18))});
        return label;
    });
}
