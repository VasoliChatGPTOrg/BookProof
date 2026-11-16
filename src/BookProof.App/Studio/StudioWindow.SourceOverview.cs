using Avalonia.Controls;
using AvaloniaEdit;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private Control LiveCodeSurface(SourceBuffer buffer)
    {
        var editor=LiveCode(buffer);if(!State.ViewFor(buffer.Side,buffer.Path).ShowSourceOverview)return editor;
        var overview=new SourceOverview(editor,buffer,line=>
        {
            if(_closed||_rendering||FileWriteInProgress||!Session.Buffers.Contains(buffer)||!CodeEditors.TryGetValue(buffer.Side+":"+buffer.Path,out var current)||!ReferenceEquals(current,editor))return;
            ActivateRenderedSubview(buffer.Side,buffer.Path,EditorView.Code);var offset=editor.Document.GetLineByNumber(line).Offset;
            editor.Select(offset,0);editor.CaretOffset=offset;editor.TextArea.Focus();RevealCodeCaret(buffer.Side,editor);
            GlobalStatus.Text=$"{buffer.Side} · {buffer.Path} · source line {line} · overview navigation";
        });RegisterViewCleanup(overview.Dispose);
        return new Grid {ColumnDefinitions=new("*,Auto"),Children={editor,AtOverview(overview)}};
        static Control AtOverview(Control control){Grid.SetColumn(control,1);return control;}
    }
}
