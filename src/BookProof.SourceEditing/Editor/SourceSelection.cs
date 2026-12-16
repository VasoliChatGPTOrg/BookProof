using AvaloniaEdit.Editing;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.SourceEditing;

public readonly record struct SourceSelection( int Anchor, int Active )
{
    public static SourceSelection Capture( TextEditor editor ) => FromOffsets( editor.CaretOffset, editor.SelectionStart, editor.SelectionLength );

    public static SourceSelection FromOffsets( int caret, int start, int length ) =>
        new( length == 0 ? caret : caret <= start ? start + length : start, caret );

    public void Restore( TextEditor editor, bool focus = false )
    {
        editor.TextArea.Selection = Selection.Create( editor.TextArea, Anchor, Active );
        editor.CaretOffset = Active;
        if ( focus )
        {
            editor.TextArea.Focus();
        }
    }

    public static void Replace( TextEditor editor, string text, Func<int, int> map )
    {
        var selection = Capture( editor );
        editor.Document.Replace( 0, editor.Document.TextLength, text );
        new SourceSelection( map( selection.Anchor ), map( selection.Active ) ).Restore( editor, true );
    }
}
