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

    /// <summary>
    /// The same selection after the text changed elsewhere, as by an edit in another view of the draft (#623): it stays at its text. Markup that is written around a text, or taken away from it, leaves
    /// the text between.
    /// </summary>
    public SourceSelection Through( string before, string after )
    {
        var changed = SourceText.ChangedRange( before, after );
        var ( offset, written, removed ) = ( changed.Offset, changed.Length, changed.Length + before.Length - after.Length );
        var wraps = written > removed;
        var lead = wraps ? after.IndexOf( before.Substring( offset, removed ), offset, written, StringComparison.Ordinal ) - offset :
            before.IndexOf( after.Substring( offset, written ), offset, removed, StringComparison.Ordinal ) - offset;
        // From the end of the text to its beginning, so that no edit moves the place of the next one.
        ( int Offset, int Removed, int Written )[] edits = lead < 0 ? [ ( offset, removed, written ) ] :
            wraps ? [ ( offset + removed, 0, written - removed - lead ), ( offset, 0, lead ) ] :
            [ ( offset + lead + written, removed - written - lead, 0 ), ( offset, lead, 0 ) ];
        var end = Math.Max( Anchor, Active );
        return new( Move( Anchor ), Move( Active ) );

        int Move( int place )
        {
            var at = place;
            foreach ( var edit in edits )
            {
                // A caret stays before text that is written at its place, and a selection does not take that text in at either end.
                if ( at < edit.Offset || at == edit.Offset && place == end )
                    continue;
                at = at >= edit.Offset + edit.Removed ? at - edit.Removed + edit.Written : Math.Min( at, edit.Offset + edit.Written );
            }

            return at;
        }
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
