using AvaloniaEdit.Editing;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    internal Func<string,Task<SourceCleanupPreview?>>? CleanupDialogOverride;
    private async Task CleanSourceAsync()
    {
        if(CommandUnavailable("clean-html") is {} reason){GlobalStatus.Text=reason;return;}
        var session=Session;var buffer=Session.Open(BookSide.Revision,State.ActivePath!);var source=buffer.Draft;var revision=buffer.Revision;
        var preview=CleanupDialogOverride!=null?await CleanupDialogOverride(source):await new SourceCleanupDialog(source).ShowDialog<SourceCleanupPreview?>(this);
        if(preview==null||_closed)return;
        if(!ReferenceEquals(session,Session)||buffer.Revision!=revision||State.ActiveSide!=BookSide.Revision||State.ActivePath!=buffer.Path||_pdfFocused||FileWriteInProgress)
        {GlobalStatus.Text="Source/context changed while the cleanup preview was open; generate a new preview.";return;}
        if(preview.Before!=source)throw new InvalidDataException("The cleanup preview does not match this draft.");
        SourceBuffer.ValidateXhtml(preview.After);if(preview.Before==preview.After){GlobalStatus.Text="No cleanup changes selected";return;}
        if(!CodeEditors.ContainsKey(BookSide.Revision+":"+buffer.Path))await SetActiveEditorAsync(EditorView.Code);
        var editor=CodeEditors[BookSide.Revision+":"+buffer.Path];var active=editor.CaretOffset;var start=editor.SelectionStart;var end=start+editor.SelectionLength;var anchor=editor.SelectionLength==0?active:active<=start?end:start;
        editor.Document.Replace(0,editor.Document.TextLength,preview.After);editor.TextArea.Selection=Selection.Create(editor.TextArea,preview.MapOffset(anchor),preview.MapOffset(active));editor.CaretOffset=preview.MapOffset(active);editor.TextArea.Focus();
        GlobalStatus.Text=$"{preview.Changes.Count} cleanup edits placed in the active draft · Ctrl/Cmd+Z undoes this edit";
    }
}
