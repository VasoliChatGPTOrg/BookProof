using Avalonia.Automation;
using Avalonia.Controls;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private void UpdateDocumentTabState(TabItem tab)
    {
        if(tab.Tag is not DocumentLocation location||Session?.BookFor(location.Side) is not {} book)return;
        var buffer=Session.Buffers.FirstOrDefault(item=>item.Side==location.Side&&item.Path==location.Path);
        var readOnly=buffer?.ReadOnly??(location.Side==BookSide.Original||book.AllDocuments.All(document=>document.Path!=location.Path));
        UpdateDocumentTabState(tab,buffer,readOnly);
    }
    private static void UpdateDocumentTabState(TabItem tab,SourceBuffer? buffer,bool readOnly)
    {
        var location=(DocumentLocation)tab.Tag!;
        var draft=buffer?.Modified==true;var invalid=draft&&buffer?.Error!=null;
        tab.Classes.Set("studio-draft",draft);tab.Classes.Set("studio-read-only",readOnly);
        if(tab.Header is TextBlock label)SetChromeText(label,System.IO.Path.GetFileName(location.Path)+(draft?" ●":""));
        var state=readOnly?"Read-only. Select and copy text.":invalid?"Invalid unapplied draft. Fix the source before Apply, Save or Export.":draft?"Unapplied draft. Apply updates the book; Save also persists the project.":"Editable. No unapplied draft.";
        AutomationProperties.SetHelpText(tab,(tab.IsSelected?"Active document. ":"")+state);
    }
    private void UpdateDocumentTabStates()
    {
        if(Session==null)return;
        var buffers=Session.Buffers.ToDictionary(buffer=>(buffer.Side,buffer.Path));
        var editable=Session.Project.After?.AllDocuments.Select(document=>document.Path).ToHashSet(StringComparer.Ordinal)??[];
        foreach(var tab in DocumentTabs.Items.OfType<TabItem>())
            if(tab.Tag is DocumentLocation location)
            {
                var buffer=buffers.GetValueOrDefault((location.Side,location.Path));
                UpdateDocumentTabState(tab,buffer,buffer?.ReadOnly??(location.Side==BookSide.Original||!editable.Contains(location.Path)));
            }
    }
}
