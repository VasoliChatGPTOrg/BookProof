using Avalonia.Controls;
using BookProof.Core;
using NativeCodeEditor=AvaloniaEdit.TextEditor;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private DocumentLocation SourceLocation(SourceBuffer buffer,int offset)
    {
        if(buffer.Error!=null||Session.BookFor(buffer.Side)?.AllDocuments.Any(d=>d.Path==buffer.Path)!=true)
            return new(buffer.Side,buffer.Path){SourceOffset=Math.Clamp(offset,0,buffer.Draft.Length)};
        if(!_codeStyleModels.TryGetValue(buffer,out var cached)||cached.Revision!=buffer.Revision)
        {cached.Model?.Dispose();cached=(buffer.Revision,new DesignDocument(buffer.ValidPreview));_codeStyleModels[buffer]=cached;}
        return cached.Model.LocationAtSource(buffer.Side,buffer.Path,offset);
    }

    private void CaptureCodeSelection(SourceBuffer buffer,NativeCodeEditor editor,DocumentViewState state)
    {
        var active=Math.Clamp(editor.CaretOffset,0,buffer.Draft.Length);var start=editor.SelectionStart;var end=start+editor.SelectionLength;
        var anchor=editor.SelectionLength==0?active:active<=start?end:start;
        state.SelectionStart=start;state.SelectionEnd=end;
        state.Selection=new(SourceLocation(buffer,anchor),SourceLocation(buffer,active));state.Position=state.Selection.Active;
    }

    private static void RestoreCodeSelection(NativeCodeEditor editor,DocumentViewState state)
    {
        var anchor=Math.Clamp(state.Selection?.Anchor.SourceOffset??state.SelectionStart,0,editor.Text.Length);
        var active=Math.Clamp(state.Selection?.Active.SourceOffset??state.SelectionEnd,0,editor.Text.Length);
        editor.TextArea.Selection=AvaloniaEdit.Editing.Selection.Create(editor.TextArea,anchor,active);editor.CaretOffset=active;
    }

    private void CaptureDesignSelection(SourceBuffer buffer,int index,string? id,int anchor,int active,int textLength)
    {
        var state=State.ViewFor(buffer.Side,buffer.Path);
        state.Selection=new(new(buffer.Side,buffer.Path,string.IsNullOrEmpty(id)?null:id,Math.Clamp(anchor,0,textLength)){BlockIndex=index},
            new(buffer.Side,buffer.Path,string.IsNullOrEmpty(id)?null:id,Math.Clamp(active,0,textLength)){BlockIndex=index});
        state.Position=state.Selection.Active;
    }
}
