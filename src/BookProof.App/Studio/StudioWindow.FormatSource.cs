using AvaloniaEdit.Editing;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private async Task FormatSourceAsync()
    {
        if(CommandUnavailable("format-source") is {} reason){GlobalStatus.Text=reason;return;}
        var buffer=Session.Open(BookSide.Revision,State.ActivePath!);var result=SourceFormatting.FormatXhtml(buffer.Draft);
        if(result.Edits.Count==0){GlobalStatus.Text="Source attributes are already formatted";return;}
        if(!CodeEditors.ContainsKey(BookSide.Revision+":"+buffer.Path))await SetActiveEditorAsync(EditorView.Code);
        var editor=CodeEditors[BookSide.Revision+":"+buffer.Path];var active=editor.CaretOffset;
        var start=editor.SelectionStart;var end=start+editor.SelectionLength;var anchor=editor.SelectionLength==0?active:active<=start?end:start;
        editor.Document.Replace(0,editor.Document.TextLength,result.Text);
        editor.TextArea.Selection=Selection.Create(editor.TextArea,result.MapOffset(anchor),result.MapOffset(active));editor.CaretOffset=result.MapOffset(active);editor.TextArea.Focus();
        GlobalStatus.Text="Source tag attributes formatted · text whitespace preserved · Ctrl/Cmd+Z undoes this edit";
    }
}
