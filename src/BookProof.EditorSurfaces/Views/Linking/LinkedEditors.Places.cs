using Avalonia.Controls.Presenters;
using Avalonia.VisualTree;
using AvaloniaEdit.Rendering;
using TextEditor = AvaloniaEdit.TextEditor;
using TextViewPosition = AvaloniaEdit.TextViewPosition;

namespace Vipl.BookProof.EditorSurfaces;

public sealed partial class LinkedEditors
{
    /// <summary>A viewport is read slightly below its top edge, so a partly hidden first line is skipped.</summary>
    private const double ReadingProbeFraction = .1;

    /// <summary>Remembers the caret, the selection and the first line of a Code editor that is no view of the pane: the second view of a split or the one in a window (#623).</summary>
    public void CapturePlace( SourceBuffer buffer, TextEditor editor, DocumentViewState view )
    {
        RememberSelection( buffer, editor, view );
        view.CodeReading = CodeReading( buffer, editor, new( editor.HorizontalOffset, editor.VerticalOffset ) );
        view.SourceHorizontalOffset = editor.HorizontalOffset;
    }

    /// <summary>Shows a remembered caret and selection in such an editor, and a place at its top.</summary>
    public void RestorePlace( SourceBuffer buffer, TextEditor editor, DocumentViewState view, ReadingPosition? place )
    {
        RestoreCodeSelection( buffer, editor, view );
        if ( place is not null )
        {
            BookPaneViews.ScrollNativeCode( editor, view.SourceHorizontalOffset, BookPaneViews.CodeLineTop( editor, ResolveSourceOffset( buffer, place.Location, 0 ), place.Fraction ) );
        }
    }

    /// <summary>
    /// The commands of a document act in such an editor once the reader works there (#623). Its caret and selection are remembered as they move, as those of the pane are.
    /// </summary>
    public void WorkBeside( SourceBuffer buffer, TextEditor editor, DocumentViewState view, Action<Action> releaseWith )
    {
        host.Views.AddBeside( view, editor, releaseWith );
        editor.TextArea.GotFocus += ( _, _ ) =>
        {
            State.WorkIn( view );
            Follow();
        };
        editor.TextArea.SelectionChanged += ( _, _ ) => Follow();
        editor.TextArea.Caret.PositionChanged += ( _, _ ) => Follow();
        // Typing moves the caret before the draft has the text.
        buffer.Changed += FollowDraft;
        releaseWith( () => buffer.Changed -= FollowDraft );
        return;

        void FollowDraft( object? sender, EventArgs args ) => Follow();

        void Follow()
        {
            if ( host.Rendering || !ReferenceEquals( State.ViewBeside( buffer.Side, buffer.Path ), view ) || editor.Text != buffer.Draft )
                return;
            RememberSelection( buffer, editor, view );
            if ( ReferenceEquals( Session.ActiveBuffer, buffer ) )
            {
                host.FollowCaret( buffer, editor.CaretOffset );
            }
        }
    }

    /// <summary>The reader goes on in the pane, so the commands act there again.</summary>
    public void WorkInPane()
    {
        var left = Session.ActiveBuffer is { } active && State.ViewBeside( active.Side, active.Path ) is not null ? active : null;
        State.WorkIn( null );
        if ( left is null )
            return;
        var view = State.ViewFor( left.Side, left.Path );
        host.FollowCaret( left, ResolveSourceOffset( left, view.Position, view.SelectionStart ) );
    }

    /// <summary>The source place at the corner of a Code viewport, given in the text of its editor, with the share of the line that is above it.</summary>
    internal ReadingPosition CodeReading( SourceBuffer buffer, TextEditor editor, Point corner )
    {
        var text = editor.TextArea.TextView;
        var height = Math.Max( 1, text.DefaultLineHeight );
        var above = corner.Y / height;
        var hidden = ( int ) ( above + DocumentViewport.UnmovedFraction );
        var line = editor.Document.GetLineByNumber( Math.Clamp( hidden + 1, 1, editor.Document.LineCount ) );
        var raw = text.GetPosition( corner.WithY( corner.Y + height * ReadingProbeFraction ) ) is { } hit && hit.Line == line.LineNumber
            ? editor.Document.GetOffset( hit.Line, hit.Column ) : line.Offset;
        var place = SourceLocation( buffer, raw );
        if ( place.BlockIndex is null && buffer.Error is null && Session.BookFor( buffer.Side )?.FindDocument( buffer.Path ) is not null &&
             SourceLocationModel( buffer ).Blocks.Select( DesignDocument.SourceStart ).FirstOrDefault( start => start >= raw && start <= line.EndOffset ) is { } opening )
        {
            place = SourceLocation( buffer, opening );
        }

        return new( place, Math.Max( 0, above - hidden ) );
    }

    /// <summary>The paragraph of Design that holds a place, or none while an invalid draft has no elements.</summary>
    public int? BlockOf( SourceBuffer buffer, DocumentLocation place ) =>
        place.BlockIndex ?? ( buffer.Error is null ? SourceLocationModel( buffer ).BlockAtAnchor( place.ElementId, place.SourceOffset ) : null );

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
        CodePlace( buffer, offset, offset ) is ( var view, { Bottom: > 0 } line ) && line.Top < view.Bounds.Height;

    private bool IsEdited( DocumentLocation place ) => place.BlockIndex is { } index &&
        host.Views[ place.Side ].TryGetLaidOutDesignBlock( ( place.Path, index ), out var block ) && block is EditableDesignParagraph { Editor.IsVisible: true };

    private ( Control Target, Rect Area )? CodePlace( SourceBuffer buffer, int start, int end )
    {
        if ( host.Views.CodeInUse( State, buffer ) is not { } code )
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
