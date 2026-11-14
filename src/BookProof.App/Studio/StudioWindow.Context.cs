using Avalonia.Automation;
using Avalonia.Controls;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private void UpdateDocumentStatus()
    {
        string text;
        if(_pdfFocused)
            text=$"PDF · {Session.Project.PdfName??"No PDF"} · Read-only · PDF page {Session.Project.PdfPage} of {_livePdfCount}";
        else if(State.ActivePath is {} path)
        {
            var buffer=Session.Buffers.FirstOrDefault(b=>b.Side==State.ActiveSide&&b.Path==path);
            var readOnly=State.ActiveSide==BookSide.Original||buffer?.ReadOnly==true;
            var status=buffer?.Error!=null?"Invalid draft":buffer?.Modified==true?"Draft":readOnly?"Read-only":"Editable";
            var scope=State.Scope==BookViewScope.CurrentHtml?"Current HTML":"Entire EPUB";
            text=$"{State.ActiveSide} · {path} · {status} · {State.Editor} · {scope}";
            if(buffer?.Error is {} error)text+=" · "+error;
        }
        else text="No document selected";
        DocumentStatus.Text=text;ToolTip.SetTip(DocumentStatus,text);AutomationProperties.SetName(DocumentStatus,text);
    }
}
