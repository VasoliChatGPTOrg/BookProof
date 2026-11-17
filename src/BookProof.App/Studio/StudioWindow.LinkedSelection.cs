using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using BookProof.Core;
using AngleSharp.Dom;
using AvaloniaEdit.Rendering;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private readonly Dictionary<( BookSide Side, string Path ), int> _designRenderRevisions = [ ];
    private bool CanLinkSelection( SourceBuffer buffer )=>buffer.Error == null && CodeEditors.ContainsKey( buffer.Side + ":" + buffer.Path ) &&
        _designRenderRevisions.GetValueOrDefault( ( buffer.Side, buffer.Path ), - 1 ) == buffer.Revision;

    private void LinkCodeSelection( SourceBuffer buffer, bool navigate = true )
    {
        if ( _rendering || _restoringLocations || ! CanLinkSelection( buffer ) )
            return;
        HighlightDesignSelection( buffer, navigate );
    }
    private void HighlightDesignSelection( SourceBuffer buffer, bool navigate = false, bool expandCaretElement = true )
    {
        if ( buffer.Error != null || _designRenderRevisions.GetValueOrDefault( ( buffer.Side, buffer.Path ), - 1 ) != buffer.Revision )
            return;
        var selection = State.ViewFor( buffer.Side, buffer.Path ).Selection;
        if ( selection == null )
            return;
        var restore = _restoringLocations;
        _restoringLocations = true;
        try
        {
            foreach ( var flow in _designAnchors.Where( p=>p.Key.Side == buffer.Side ).Select( p=>p.Value.GetVisualAncestors( ).OfType<DocumentFlowPanel>( ).FirstOrDefault( ) ).OfType<DocumentFlowPanel>( ).Distinct( ) )
            {
                flow.SelectElementBlock( null );
            }

            if ( selection.Active.BlockIndex is not { } active || ! _designAnchors.TryGetValue( ( buffer.Side, buffer.Path, active ), out var target ) )
                return;
            target.GetVisualAncestors( ).OfType<DocumentFlowPanel>( ).FirstOrDefault( )?.SelectElementBlock( target );
            var model = SourceLocationModel( buffer );
            var anchor = selection.Anchor.BlockIndex ?? active;
            var first = Math.Min( anchor, active );
            var last = Math.Max( anchor, active );
            var backward = selection.Direction == SelectionDirection.Backward;
            var start = backward ? selection.Active:selection.Anchor;
            var end = backward ? selection.Anchor:selection.Active;
            foreach ( var ( key, control ) in _designAnchors.Where( p=>p.Key.Side == buffer.Side && p.Key.Path == buffer.Path ) )
            {
                var display = control as SelectableTextBlock ?? ( control as Grid )?.Children.OfType<SelectableTextBlock>( ).FirstOrDefault( );
                if ( display == null )
                    continue;
                if ( key.Index < first || key.Index > last )
                {
                    display.SelectionStart = display.SelectionEnd = 0;
                    continue;
                }
                var a = key.Index == first ? start.TextOffset:0;
                var b = key.Index == last ? end.TextOffset:model.Blocks[ key.Index ].TextContent.Length;
                display.SelectionStart = backward ? b:a;
                display.SelectionEnd = backward ? a:b;
            }
            if ( expandCaretElement && selection.Direction == SelectionDirection.None && selection.Active.SourceOffset is { } offset && model.ElementAtSourceOffset( offset ) is { } inline &&
                inline != model.Blocks[ active ] && inline.Ancestors<IElement>( ).Contains( model.Blocks[ active ] ) && inline.SourceReference?.Position.Index is { } opening )
            {
                var display = target as SelectableTextBlock ?? ( target as Grid )?.Children.OfType<SelectableTextBlock>( ).FirstOrDefault( );
                var begin = model.LocationAtSource( buffer.Side, buffer.Path, opening ).TextOffset;
                if ( display != null )
                {
                    display.SelectionStart = begin;
                    display.SelectionEnd = Math.Min( model.Blocks[ active ].TextContent.Length, begin + inline.TextContent.Length );
                }
            }
            if ( navigate )
            {
                target.BringIntoView( );
            }

            UpdateLayout( );
        }
        finally
        {
            _restoringLocations = restore;
        }
    }
    private void LinkDesignSelection( SourceBuffer buffer, bool navigate = true )
    {
        if ( _rendering || _restoringLocations || ! CanLinkSelection( buffer ) )
            return;
        var view = State.ViewFor( buffer.Side, buffer.Path );
        var selection = view.Selection;
        if ( selection == null )
            return;
        if ( selection.Active.BlockIndex == null && selection.Active.ElementId == null )
            return;
        var code = CodeEditors[ buffer.Side + ":" + buffer.Path ];
        var model = SourceLocationModel( buffer );
        var backward = selection.Direction == SelectionDirection.Backward;
        var anchor = model.SourceOffsetAtLocation( selection.Anchor, backward );
        var active = model.SourceOffsetAtLocation( selection.Active, ! backward && selection.Direction != SelectionDirection.None );
        if ( anchor == null || active == null )
            return;
        var restore = _restoringLocations;
        _restoringLocations = true;
        try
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
            new SourceSelection( anchor.Value, active.Value ).Restore( code );
            if ( navigate )
            {
                RevealCodeCaret( buffer.Side, code );
            }
            if ( selection.Active.BlockIndex is { } block && _designAnchors.TryGetValue( ( buffer.Side, buffer.Path, block ), out var target ) )
            {
                target.GetVisualAncestors( ).OfType<DocumentFlowPanel>( ).FirstOrDefault( )?.SelectElementBlock( target );
            }

            UpdateLayout( );
        }
        finally
        {
            _restoringLocations = restore;
        }
    }
    private void RevealCodeCaret( BookSide side, AvaloniaEdit.TextEditor code )
    {
        SourceFeatures.GetValueOrDefault( code )?.Reveal( code.SelectionStart, code.SelectionLength );
        code.ScrollTo( code.TextArea.Caret.Line, code.TextArea.Caret.Column );
        if ( _codeBookScrolls.TryGetValue( side, out var outer ) && outer.Content is Control content )
        {
            UpdateLayout( );
            var textView = code.TextArea.TextView;
            var point = textView.GetVisualPosition( code.TextArea.Caret.Position, VisualYPosition.LineMiddle ) - textView.ScrollOffset;
            if ( textView.TranslatePoint( point, content ) is { } caret )
            {
                outer.Offset = new( Math.Max( 0, caret.X - outer.Viewport.Width / 2 ), Math.Max( 0, caret.Y - outer.Viewport.Height / 2 ) );
            }
        }
    }
    private void RestoreLinkedSelection( SourceBuffer buffer, bool navigate = false )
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
