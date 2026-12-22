using Avalonia.Input;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using Selection = AvaloniaEdit.Editing.Selection;

namespace Vipl.BookProof.SourceEditing;

/// <summary>Selects source text with a finger or a pen (#573), for which the editor control only moves its caret.</summary>
internal sealed class SourceTouchSelection : TouchSelection
{
    private readonly TextArea _area;

    private SourceTouchSelection( TextArea area ) : base( area, area.TextView )
    {
        _area = area;
        area.SelectionChanged += ( _, _ ) => Follow();
        area.Caret.PositionChanged += ( _, _ ) => Follow();
        View.PointerPressed += LeaveTouchToGestures;
    }

    private TextView View => _area.TextView;

    internal static void Attach( TextArea area ) => _ = new SourceTouchSelection( area );

    protected override ( int Start, int End ) Selected =>
        _area.Selection is { IsEmpty: false, SurroundingSegment: var segment } ? ( segment.Offset, segment.EndOffset ) : ( _area.Caret.Offset, _area.Caret.Offset );

    protected override void SelectRange( int anchor, int active )
    {
        _area.Selection = Selection.Create( _area, anchor, active );
        _area.Caret.Offset = active;
        _area.Caret.BringCaretToView();
    }

    protected override int? OffsetAt( Point point ) =>
        View.GetPosition( InDocument( point ) ) is { } position ? _area.Document.GetOffset( position.Location ) : null;

    /// <summary>The word that a double click of the mouse selects.</summary>
    protected override ( int Start, int End )? WordAt( Point point )
    {
        if ( View.GetPositionFloor( InDocument( point ) ) is not { } position )
            return null;
        var line = View.GetOrConstructVisualLine( _area.Document.GetLineByNumber( position.Line ) );
        var start = Math.Max( 0, line.GetNextCaretPosition( position.VisualColumn + 1, LogicalDirection.Backward, CaretPositioningMode.WordStartOrSymbol, false ) );
        var end = line.GetNextCaretPosition( start, LogicalDirection.Forward, CaretPositioningMode.WordBorderOrSymbol, false );
        return ( OffsetOf( start ), OffsetOf( end < 0 ? line.VisualLength : end ) );

        int OffsetOf( int column ) => line.FirstDocumentLine.Offset + line.GetRelativeOffset( column );
    }

    protected override Rect CaretAt( int offset )
    {
        var location = _area.Document.GetLocation( offset );
        return new( PointAt( VisualYPosition.LineTop ), PointAt( VisualYPosition.LineBottom ) );

        Point PointAt( VisualYPosition edge ) => View.GetVisualPosition( new( location ), edge ) - View.ScrollOffset;
    }

    /// <summary>
    /// Keeps the press of a finger from the editor control, which would move its caret and take the focus although the finger may be about to scroll.
    /// An element in the text, such as the mark of a folded section, has seen the press already.
    /// </summary>
    private static void LeaveTouchToGestures( object? sender, PointerPressedEventArgs e ) => e.Handled |= e.Pointer.Type != PointerType.Mouse;

    /// <summary>A point of the text view as a point of its document. Above or below the shown text it stands for the first or last shown line.</summary>
    private Point InDocument( Point point )
    {
        View.EnsureVisualLines();
        var shown = Math.Clamp( point.Y, 0, View.Bounds.Height ) + View.ScrollOffset.Y;
        return new( point.X + View.ScrollOffset.X, Math.Min( shown, View.DocumentHeight - 1 ) );
    }
}
