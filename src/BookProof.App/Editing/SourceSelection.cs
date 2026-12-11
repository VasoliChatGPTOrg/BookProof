using AvaloniaEdit.Editing;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App.Editing;

internal readonly record struct SourceSelection( int Anchor, int Active )
{
    internal static SourceSelection Capture( TextEditor editor )
    {
        var active = editor.CaretOffset;
        var start = editor.SelectionStart;
        var anchor = editor.SelectionLength == 0 ? active
            : active <= start ? start + editor.SelectionLength : start;
        return new( anchor, active );
    }

    internal void Restore( TextEditor editor, bool focus = false )
    {
        editor.TextArea.Selection = Selection.Create( editor.TextArea, Anchor, Active );
        editor.CaretOffset = Active;
        if ( focus )
        {
            editor.TextArea.Focus();
        }
    }

    internal static void Replace( TextEditor editor, string text, Func<int, int> map )
    {
        var selection = Capture( editor );
        editor.Document.Replace( 0, editor.Document.TextLength, text );
        new SourceSelection( map( selection.Anchor ), map( selection.Active ) ).Restore( editor, true );
    }
}
