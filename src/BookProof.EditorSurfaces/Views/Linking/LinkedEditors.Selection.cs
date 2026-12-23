using AngleSharp.Dom;
using Avalonia.VisualTree;
using AvaloniaEdit.Rendering;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.EditorSurfaces;

public sealed partial class LinkedEditors
{
    private bool CanLinkSelection( SourceBuffer buffer ) => buffer.Error is null && host.Views[ buffer.Side ].Editors.ContainsKey( buffer.Path ) &&
        host.Views[ buffer.Side ].HasCurrentDesign( buffer );

    private void LinkCodeSelection( SourceBuffer buffer, bool navigate = true )
    {
        if ( host.Rendering || host.Restoring.Suppressed || !CanLinkSelection( buffer ) )
            return;
        HighlightDesignSelection( buffer, navigate );
    }

    public void HighlightDesignSelection( SourceBuffer buffer, bool navigate = false, bool expandCaretElement = true )
    {
        if ( buffer.Error is not null || !host.Views[ buffer.Side ].HasCurrentDesign( buffer ) )
            return;
        var selection = State.ViewFor( buffer.Side, buffer.Path ).Selection;
        if ( selection is null )
            return;
        using ( host.Restoring.Enter() )
        {
            var pane = host.Views[ buffer.Side ];
            pane.DesignFlow?.SelectElementBlock( null );
            if ( selection.Active.BlockIndex is not { } active || !pane.TryGetDesignBlock( ( buffer.Path, active ), out var target ) )
                return;
            pane.DesignFlow?.SelectElementBlock( target );
            var model = SourceLocationModel( buffer );
            var anchor = selection.Anchor.BlockIndex ?? active;
            var first = Math.Min( anchor, active );
            var last = Math.Max( anchor, active );
            var backward = selection.Direction == SelectionDirection.Backward;
            var start = backward ? selection.Active : selection.Anchor;
            var end = backward ? selection.Anchor : selection.Active;
            foreach ( var ( key, control ) in host.Views[ buffer.Side ].DesignBlocks.Where( p => p.Key.Path == buffer.Path ) )
            {
                var display = EditableDesignParagraph.DisplayOf( control );
                if ( display is null )
                    continue;
                if ( key.Index < first || key.Index > last )
                {
                    display.SelectionStart = display.SelectionEnd = 0;
                    continue;
                }
                var a = key.Index == first ? start.TextOffset : 0;
                var b = key.Index == last ? end.TextOffset : model.Blocks[ key.Index ].TextContent.Length;
                DesignTextSelection.Select( display, backward ? b : a, backward ? a : b );
            }
            if ( expandCaretElement && selection is { Direction: SelectionDirection.None, Active.SourceOffset: { } offset } && model.ElementAtSourceOffset( offset ) is { } inline &&
                 inline != model.Blocks[ active ] && inline.Ancestors<IElement>().Contains( model.Blocks[ active ] ) && DesignDocument.SourceStart( inline ) is { } opening )
            {
                var display = EditableDesignParagraph.DisplayOf( target );
                var begin = model.LocationAtSource( buffer.Side, buffer.Path, opening ).TextOffset;
                if ( display is not null )
                {
                    var limit = Math.Min( model.Blocks[ active ].TextContent.Length, begin + inline.TextContent.Length );
                    DesignTextSelection.Select( display, begin, limit );
                }
            }
            if ( navigate )
            {
                target.BringIntoView();
            }

            host.UpdateLayout();
        }
    }

    public void LinkDesignSelection( SourceBuffer buffer, bool navigate = true )
    {
        if ( host.Rendering || host.Restoring.Suppressed || !CanLinkSelection( buffer ) )
            return;
        var view = State.ViewFor( buffer.Side, buffer.Path );
        var selection = view.Selection;
        if ( selection is null )
            return;
        if ( selection.Active.BlockIndex is null && selection.Active.ElementId is null )
            return;
        var code = host.Views[ buffer.Side ].Editors[ buffer.Path ];
        var model = SourceLocationModel( buffer );
        var backward = selection.Direction == SelectionDirection.Backward;
        var anchor = model.SourceOffsetAtLocation( selection.Anchor, backward );
        var active = model.SourceOffsetAtLocation( selection.Active, !backward && selection.Direction != SelectionDirection.None );
        if ( anchor is null || active is null )
            return;
        using ( host.Restoring.Enter() )
        {
            view.Selection = new( selection.Anchor with
            {
                SourceOffset = anchor
            }, selection.Active with
            {
                SourceOffset = active
            } );
            view.Position = view.Selection.Active;
            view.SelectionStart = Math.Min( anchor.Value, active.Value );
            view.SelectionEnd = Math.Max( anchor.Value, active.Value );
            host.Restore( code, anchor.Value, active.Value );
            if ( navigate )
            {
                RevealCodeCaret( buffer.Side, code );
            }
            if ( selection.Active.BlockIndex is { } block && host.Views[ buffer.Side ].TryGetDesignBlock( ( buffer.Path, block ), out var target ) )
            {
                host.Views[ buffer.Side ].DesignFlow?.SelectElementBlock( target );
            }

            host.UpdateLayout();
        }
    }

    /// <summary>Puts the caret at a place in the Code editor of its resource; false when no Code editor shows it.</summary>
    public bool RevealInCode( DocumentLocation location )
    {
        if ( Session.FindBuffer( location.Side, location.Path ) is not { } buffer || host.Views.CodeInUse( State, buffer ) is not { } code )
            return false;
        if ( location.SourceOffset is { } offset )
        {
            var caret = Math.Clamp( offset, 0, code.Text.Length );
            host.Restore( code, caret, caret );
        }

        code.TextArea.Focus();
        RevealCodeCaret( location.Side, code );
        return true;
    }

    public void RevealCodeCaret( BookSide side, TextEditor code )
    {
        host.Reveal( code );
        code.ScrollTo( code.TextArea.Caret.Line, code.TextArea.Caret.Column );
        // An editor beside the pane scrolls by itself.
        if ( host.Views[ side ].CodeScroll is not { Content: Control content } outer || !content.IsVisualAncestorOf( code ) )
            return;
        host.UpdateLayout();
        var textView = code.TextArea.TextView;
        var point = textView.GetVisualPosition( code.TextArea.Caret.Position, VisualYPosition.LineMiddle ) - textView.ScrollOffset;
        if ( textView.TranslatePoint( point, content ) is { } caret )
        {
            outer.Offset = new( Math.Max( 0, caret.X - outer.Viewport.Width / 2 ), Math.Max( 0, caret.Y - outer.Viewport.Height / 2 ) );
        }
    }

    public void RestoreLinkedSelection( SourceBuffer buffer, bool navigate = false )
    {
        if ( State.ActiveResources.GetValueOrDefault( buffer.Side ) != buffer.Path )
            return;
        if ( State.ViewFor( buffer.Side, buffer.Path ).ActiveSubview == EditorView.Code )
        {
            LinkCodeSelection( buffer, navigate );
        }
        else
        {
            LinkDesignSelection( buffer, navigate );
        }
    }
}
