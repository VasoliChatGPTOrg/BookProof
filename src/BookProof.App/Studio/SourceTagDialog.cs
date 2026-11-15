using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using BookProof.Core;

namespace BookProof.App;

internal sealed class SourceTagDialog : Window
{
    internal SourceTagDialog(bool wrap)
    {
        Classes.Add("studio");Title=wrap?"Wrap source selection":"Rename source element";Width=490;SizeToContent=SizeToContent.Height;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var tag=new ComboBox {ItemsSource=wrap?SourceStructure.InlineTags:SourceStructure.InlineTags.Concat(SourceStructure.ParagraphTags).ToArray(),SelectedItem=wrap?"span":"strong",MinWidth=150};AutomationProperties.SetName(tag,"XHTML tag");
        var apply=new Button {Content=wrap?"Wrap selection":"Rename element",IsDefault=true,Classes={"studio-primary"}};var cancel=new Button {Content="Cancel",IsCancel=true};
        apply.Click+=(_,_)=>{if(tag.SelectedItem is string name)Close(name);};cancel.Click+=(_,_)=>Close();
        Content=new StackPanel {Margin=new Thickness(24),Spacing=16,Children={new TextBlock {Text=Title,FontSize=20},new TextBlock {Text=wrap?"Wrap complete phrasing content inside the XHTML body. Text and existing markup are retained. The new semantic tag can change styling.":"Rename the element containing the source selection. Inline tags can become other supported inline tags; paragraphs and headings can become other paragraph/heading tags. IDs and all attributes are retained. CSS matching and semantics can change.",TextWrapping=TextWrapping.Wrap},tag,StudioWindow.Row(cancel,apply)}};
    }
}
