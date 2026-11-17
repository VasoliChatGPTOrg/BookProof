using BookProof.Core;
using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private DocumentLocation SourceLocation( SourceBuffer buffer, int offset )
    {
        if ( buffer.Error != null || Session.BookFor( buffer.Side )?.AllDocuments.Any( d=>d.Path == buffer.Path ) != true )
            return new( buffer.Side, buffer.Path )
            {
                SourceOffset = Math.Clamp( offset, 0, buffer.Draft.Length )
            };
        return SourceLocationModel( buffer ).LocationAtSource( buffer.Side, buffer.Path, offset );
    }
    private DesignDocument SourceLocationModel( SourceBuffer buffer )
    {
        if ( ! _codeStyleModels.TryGetValue( buffer, out var cached ) || cached.Revision != buffer.Revision )
        {
            cached.Model?.Dispose( );
            cached = ( buffer.Revision, new DesignDocument( buffer.ValidPreview, Session.BookFor( buffer.Side ), buffer.Path ) );
            _codeStyleModels[ buffer ] = cached;
        }
        return cached.Model;
    }

    private void CaptureCodeSelection( SourceBuffer buffer, NativeCodeEditor editor, DocumentViewState state )
    {
        var selection = SourceSelection.Capture( editor );
        var active = Math.Clamp( selection.Active, 0, buffer.Draft.Length );
        var anchor = selection.Anchor;
        var start = editor.SelectionStart;
        var end = start + editor.SelectionLength;
        state.SelectionStart = start;
        state.SelectionEnd = end;
        state.Selection = new( SourceLocation( buffer, anchor ), SourceLocation( buffer, active ) );
        state.Position = state.Selection.Active;
        if ( editor.IsKeyboardFocusWithin )
        {
            LinkCodeSelection( buffer );
            NavigationChanged( buffer.Side, false );
        }
    }

    private int ResolveSourceOffset( SourceBuffer buffer, DocumentLocation? location, int fallback )
    {
        if ( location == null )
            return Math.Clamp( fallback, 0, buffer.Draft.Length );
        if ( buffer.Error != null || Session.BookFor( buffer.Side )?.AllDocuments.Any( d=>d.Path == buffer.Path ) != true )
            return Math.Clamp( location.SourceOffset ?? fallback, 0, buffer.Draft.Length );
        using var model = new DesignDocument( buffer.ValidPreview );
        return model.SourceOffsetAtLocation( location ) ?? Math.Clamp( location.SourceOffset ?? fallback, 0, buffer.Draft.Length );
    }
    private void RestoreCodeSelection( SourceBuffer buffer, NativeCodeEditor editor, DocumentViewState state )
    {
        var anchor = ResolveSourceOffset( buffer, state.Selection?.Anchor, state.SelectionStart );
        var active = ResolveSourceOffset( buffer, state.Selection?.Active, state.SelectionEnd );
        new SourceSelection( anchor, active ).Restore( editor );
    }

    private void CaptureDesignSelection( SourceBuffer buffer, int index, string? id, int anchor, int active, int textLength )
    {
        var state = State.ViewFor( buffer.Side, buffer.Path );
        state.ActiveSubview = EditorView.Design;
        state.Selection = new( new( buffer.Side, buffer.Path, string.IsNullOrEmpty( id ) ? null:id, Math.Clamp( anchor, 0, textLength ) )
        {
            BlockIndex = index
        },
            new( buffer.Side, buffer.Path, string.IsNullOrEmpty( id ) ? null:id, Math.Clamp( active, 0, textLength ) )
            {
                BlockIndex = index
            } );
        state.Position = state.Selection.Active;
        LinkDesignSelection( buffer );
        if ( State.ActiveSide == buffer.Side && State.ActivePath == buffer.Path )
        {
            UpdateStyleInspector( );
            UpdateDocumentStatus( );
        }
        NavigationChanged( buffer.Side, false );
    }
}
