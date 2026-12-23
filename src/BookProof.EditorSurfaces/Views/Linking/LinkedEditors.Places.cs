using Avalonia.Controls.Presenters;
using Avalonia.VisualTree;
using AvaloniaEdit.Rendering;
using TextViewPosition = AvaloniaEdit.TextViewPosition;

namespace Vipl.BookProof.EditorSurfaces;

public sealed partial class LinkedEditors
{
    /// <summary>Where Code or Design draws the first line of a source range: a control and the area in it. Null when no part of it is in sight.</summary>
    public ( Control Target, Rect Area )? PlaceOf( SourceBuffer buffer, int start, int end, bool code ) =>
        ( code ? CodePlace( buffer, start, end ) : DesignPlace( buffer, start, end ) ) is { } place && place.Target.GetTransformedBounds() is { } shown &&
        shown.Clip.Intersects( place.Area.TransformToAABB( shown.Transform ) ) ? place : null;

    /// <summary>
    /// Whether the reader sees a range marked, at its beginning or at its end: as selected text, or as the caret of an editor. Code is read by lines, so there it is enough that the line of the
    /// mark is on the screen, however far it is scrolled to the side.
    /// </summary>
    public bool ShowsMark( SourceBuffer buffer, int start, int end, bool code ) => code
        ? ShowsCodeLine( buffer, start ) || ShowsCodeLine( buffer, end )
        : ( start < end || IsEdited( SourceLocation( buffer, start ) ) ) && ( PlaceOf( buffer, start, end, code ) ?? PlaceOf( buffer, end, end, code ) ) is not null;

    private bool ShowsCodeLine( SourceBuffer buffer, int offset ) =>
        CodePlace( buffer, offset, offset ) is var ( view, line ) && line.Bottom > 0 && line.Top < view.Bounds.Height;

    private bool IsEdited( DocumentLocation place ) => place.BlockIndex is { } index &&
        host.Views[ place.Side ].TryGetLaidOutDesignBlock( ( place.Path, index ), out var block ) && block is EditableDesignParagraph { Editor.IsVisible: true };

    private ( Control Target, Rect Area )? CodePlace( SourceBuffer buffer, int start, int end )
    {
        if ( !host.Views[ buffer.Side ].Editors.TryGetValue( buffer.Path, out var code ) )
            return null;
        var view = code.TextArea.TextView;
        var first = PointAt( start );
        return ( view, new Rect( first, new Size( Math.Max( 1, PointAt( end ).X - first.X ), view.DefaultLineHeight ) ) );

        Point PointAt( int offset ) =>
            view.GetVisualPosition( new TextViewPosition( code.Document.GetLocation( Math.Clamp( offset, 0, code.Document.TextLength ) ) ), VisualYPosition.LineTop ) - view.ScrollOffset;
    }

    private ( Control Target, Rect Area )? DesignPlace( SourceBuffer buffer, int start, int end )
    {
        var first = SourceLocation( buffer, start );
        if ( first.BlockIndex is not { } index || !host.Views[ buffer.Side ].TryGetDesignBlock( ( buffer.Path, index ), out var block ) )
            return null;
        if ( block is EditableDesignParagraph { Editor: { IsVisible: true } editor } )
            return EditorPlace( block, editor );
        if ( EditableDesignParagraph.DisplayOf( block ) is not { } display )
            return ( block, new Rect( block.Bounds.Size ) );
        var last = SourceLocation( buffer, end );
        var from = DesignTextSelection.DisplayOffset( display, first.TextOffset );
        var length = last.BlockIndex == index ? DesignTextSelection.DisplayOffset( display, last.TextOffset ) - from : 1;
        var area = display.TextLayout.HitTestTextRange( from, Math.Max( 1, length ) ).FirstOrDefault();
        return ( display, area.Translate( new( display.Padding.Left, display.Padding.Top ) ) );
    }

    /// <summary>A paragraph that is being edited shows its text in the text box, so its caret is the place. The box closes when the focus leaves it.</summary>
    private static ( Control Target, Rect Area ) EditorPlace( Control block, TextBox editor ) =>
        editor.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault() is { } text && text.TranslatePoint( default, block ) is { } corner
            ? ( block, text.TextLayout.HitTestTextPosition( editor.CaretIndex ).Translate( corner ) )
            : ( block, new Rect( block.Bounds.Size ) );
}
