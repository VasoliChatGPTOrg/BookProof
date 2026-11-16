using Avalonia.Automation;
using Avalonia.Controls;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private const string ResourceEditingHelp="Each HTML resource has its own editor and draft. Selection, typing, paste and paragraph edits stay within that file. Joining or splitting EPUB files requires a separate structural command and is not available here.";
    private TextBlock ResourceBoundary(SourceBuffer buffer,string caption,bool design=false)
    {
        var label=ChromeText(buffer.Path+caption,"muted");
        if(design)label.Margin=new Avalonia.Thickness(0,12,0,4);
        label.Tag=new DocumentLocation(buffer.Side,buffer.Path);
        AutomationProperties.SetName(label,$"{buffer.Side} resource boundary: {buffer.Path}");
        AutomationProperties.SetHelpText(label,ResourceEditingHelp);ToolTip.SetTip(label,buffer.Path+"\n"+ResourceEditingHelp);
        return label;
    }
}
