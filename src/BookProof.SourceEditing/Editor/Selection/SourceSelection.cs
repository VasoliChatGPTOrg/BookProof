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
    /// The same selection after the source changed elsewhere, as by an edit in another view of the draft (#623): it stays at its text. Where an edit changes only the markup around a text, or Undo takes
    /// such an edit back, every place goes along with its character.
    /// </summary>
    public SourceSelection Through( string before, string after )
    {
        var changed = SourceText.ChangedRange( before, after );
        var ( offset, removed, written ) = ( changed.Offset, changed.Length + before.Length - after.Length, changed.Length );
        var insideTag = offset > 0 && before.LastIndexOf( '<', offset - 1 ) > before.LastIndexOf( '>', offset - 1 );
        var ( old, now ) = ( TextIn( before, removed ), TextIn( after, written ) );
        var sameText = old.Count > 0 && old.Select( place => before[ place ] ).SequenceEqual( now.Select( place => after[ place ] ) );
        var ( end, isCaret ) = ( Math.Max( Anchor, Active ), Anchor == Active );
        return new( Move( Anchor ), Move( Active ) );

        // The places of the characters in the changed part that are text and not markup.
        List<int> TextIn( string source, int length )
        {
            var ( places, tag ) = ( new List<int>(), insideTag );
            for ( var place = offset; place < offset + length; place ++ )
            {
                tag |= source[ place ] == '<';
                if ( !tag )
                {
                    places.Add( place );
                }

                tag &= source[ place ] != '>';
            }

            return places;
        }

        int Move( int place )
        {
            // A caret stays before text that is written at its place, and a selection does not take that text in at either end.
            if ( place < offset || !sameText && place == offset && place == end )
                return place;
            if ( place > offset + removed || !sameText )
                return place >= offset + removed ? place - removed + written : Math.Min( place, offset + written );
            var index = old.BinarySearch( place );
            var next = index < 0 ? ~ index : index;
            // The end of a selection belongs to the character before it, as a caret does that stands behind its text, and every other place to the character after it.
            if ( isCaret ? index < 0 : place == end )
                return next > 0 ? now[ next - 1 ] + 1 : Math.Min( place, now[ 0 ] );
            return next < now.Count ? now[ next ] : Math.Max( place - removed + written, now[ ^ 1 ] + 1 );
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
