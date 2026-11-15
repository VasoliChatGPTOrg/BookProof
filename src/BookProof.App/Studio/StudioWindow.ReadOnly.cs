using Avalonia.Automation;
using Avalonia.Controls;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private static void AttachOriginalReading(SelectableTextBlock display,SourceBuffer buffer)
    {
        AutomationProperties.SetHelpText(display,$"Read-only original · {buffer.Path}. Select text to copy with Ctrl/Cmd+C or the context menu. Book content cannot be edited here.");
        var copy=new MenuItem {Header="Copy selected text"};var all=new MenuItem {Header="Select paragraph"};
        copy.Click+=(_,_)=>display.Copy();all.Click+=(_,_)=>display.SelectAll();
        var menu=new ContextMenu {Items={copy,all}};menu.Opening+=(_,_)=>copy.IsEnabled=display.CanCopy;display.ContextMenu=menu;
    }
}
