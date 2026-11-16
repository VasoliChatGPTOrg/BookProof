using Avalonia.Automation;
using Avalonia.Controls;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private sealed record BookSourceHeader(Border Heading,TextBlock File,TextBlock Role,Viewbox Icon);
    private readonly Dictionary<BookSide,BookSourceHeader> _sourceHeaders=[];

    private void AttachBookSourceHeader(BookSide side,Border heading,TextBlock file,TextBlock role,Viewbox icon)
    {
        var header=new BookSourceHeader(heading,file,role,icon);_sourceHeaders[side]=header;
        heading.Name=$"Studio{side}SourceHeader";file.Name=$"Studio{side}SourceFile";role.Name=$"Studio{side}SourceRole";
        RegisterViewCleanup(()=>{if(_sourceHeaders.GetValueOrDefault(side)==header)_sourceHeaders.Remove(side);});
        UpdateBookSourceHeaders();
    }

    private void UpdateBookSourceHeaders()
    {
        foreach(var (side,header) in _sourceHeaders)
        {
            if(Session?.BookFor(side) is not {} book)continue;
            var path=side==State.ActiveSide?State.ActivePath:State.ActiveResources.GetValueOrDefault(side);
            if(path==null||!book.Resources.ContainsKey(path))path=book.Documents.FirstOrDefault()?.Path;
            if(path==null)continue;
            var buffer=Session.Buffers.FirstOrDefault(item=>item.Side==side&&item.Path==path);
            var readOnly=buffer?.ReadOnly??(side==BookSide.Original||book.AllDocuments.All(document=>document.Path!=path));
            if(header.Icon.Child is Avalonia.Controls.Shapes.Path icon)icon.Data=IconGeometries[readOnly?"lock":"edit"];
            SetChromeText(header.File,path);SetChromeText(header.Role,readOnly?"Read-only":"Editable");
            var identity=$"{side} · {book.Name} · {path} · {header.Role.Text}";
            header.Heading.Tag=new DocumentLocation(side,path);ToolTip.SetTip(header.Heading,identity);AutomationProperties.SetName(header.Heading,identity);
            AutomationProperties.SetHelpText(header.Heading,readOnly?"Select and copy text. This source cannot be changed.":"Edits change the revision draft. Apply, Save and Export never overwrite the original source.");
        }
    }
}
