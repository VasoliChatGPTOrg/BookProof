using AvaloniaEdit.Editing;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.SourceEditing;

public readonly record struct SourceSelection( int Anchor, int Active )
{
    public static SourceSelection Capture( TextEditor editor ) => FromOffsets( editor.CaretOffset, editor.SelectionStart, editor.SelectionLength );

    public static SourceSelection FromOffsets( int caret, int start, int length ) =>
        new( length == 0 ? caret : caret <= start ? start + length : start, caret );

    /// <summary>Preserves the direction of a selection when another view shortens the shared draft.</summary>
    public SourceSelection Clamp( int length ) => new( Math.Clamp( Anchor, 0, length ), Math.Clamp( Active, 0, length ) );

    /// <summary>The same selection after the text changed elsewhere, as by an edit in another view of the draft (#623): what stands behind the change moves with its text.</summary>
    public SourceSelection Through( string before, string after )
    {
        var changed = SourceText.ChangedRange( before, after );
        var ( growth, written ) = ( after.Length - before.Length, changed.Offset + changed.Length );
        var end = Math.Max( Anchor, Active );
        return new( Map( Anchor ), Map( Active ) );

        // A caret stays before text that is written at its place, and a selection does not take that text in at either end.
        int Map( int offset ) => offset < changed.Offset || offset == changed.Offset && offset == end ? offset :
            offset + growth >= written ? offset + growth : Math.Min( offset, written );
    }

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
