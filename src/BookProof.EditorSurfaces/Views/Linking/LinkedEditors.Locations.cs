using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.EditorSurfaces;

public sealed partial class LinkedEditors
{
    public DocumentLocation SourceLocation( SourceBuffer buffer, int offset )
    {
        if ( buffer.Error is not null || Session.BookFor( buffer.Side )?.FindDocument( buffer.Path ) is null )
        {
            return new( buffer.Side, buffer.Path )
            {
                SourceOffset = Math.Clamp( offset, 0, buffer.Draft.Length )
            };
        }

        return SourceLocationModel( buffer ).LocationAtSource( buffer.Side, buffer.Path, offset );
    }

    public DesignDocument SourceLocationModel( SourceBuffer buffer ) => host.Views[ buffer.Side ].SourceModel( buffer, Session.BookFor( buffer.Side ) );

    public void CaptureCodeSelection( SourceBuffer buffer, NativeCodeEditor editor, DocumentViewState state )
    {
        RememberSelection( buffer, editor, state );
        if ( !editor.IsKeyboardFocusWithin )
            return;
        LinkCodeSelection( buffer );
        host.Moved( buffer.Side, true );
    }

    private void RememberSelection( SourceBuffer buffer, NativeCodeEditor editor, DocumentViewState state )
    {
        var ( anchor, captured ) = host.Capture( editor );
        var active = Math.Clamp( captured, 0, buffer.Draft.Length );
        var start = editor.SelectionStart;
        var end = start + editor.SelectionLength;
        state.SelectionStart = start;
        state.SelectionEnd = end;
        state.Selection = new( SourceLocation( buffer, anchor ), SourceLocation( buffer, active ) );
        state.Position = state.Selection.Active;
    }

    public int ResolveSourceOffset( SourceBuffer buffer, DocumentLocation? location, int fallback )
    {
        if ( location is null )
            return Math.Clamp( fallback, 0, buffer.Draft.Length );
        if ( buffer.Error is not null || Session.BookFor( buffer.Side )?.FindDocument( buffer.Path ) is null )
            return Math.Clamp( location.SourceOffset ?? fallback, 0, buffer.Draft.Length );
        return SourceLocationModel( buffer ).SourceOffsetAtLocation( location ) ?? Math.Clamp( location.SourceOffset ?? fallback, 0, buffer.Draft.Length );
    }

    public void RestoreCodeSelection( SourceBuffer buffer, NativeCodeEditor editor, DocumentViewState state )
    {
        var anchor = ResolveSourceOffset( buffer, state.Selection?.Anchor, state.SelectionStart );
        var active = ResolveSourceOffset( buffer, state.Selection?.Active, state.SelectionEnd );
        host.Restore( editor, anchor, active );
    }

    public void CaptureDesignSelection( SourceBuffer buffer, int index, string? id, int anchor, int active, int textLength, int? anchorSource = null, int? activeSource = null )
    {
        var state = State.ViewFor( buffer.Side, buffer.Path );
        state.ActiveSubview = EditorView.Design;
        state.Selection = DesignSelection( buffer, index, id, anchor, active, textLength, anchorSource, activeSource );
        state.Position = state.Selection.Active;
        LinkDesignSelection( buffer );
        if ( State.ActiveSide == buffer.Side && State.ActivePath == buffer.Path )
        {
            host.RefreshSelection();
        }
        host.Moved( buffer.Side, false );
    }

    /// <summary>Clamp each endpoint to the rendered paragraph while preserving direction and exact source anchors.</summary>
    public static DocumentSelection DesignSelection( SourceBuffer buffer, int index, string? id, int anchor, int active, int textLength, int? anchorSource, int? activeSource )
    {
        return new( Endpoint( anchor, anchorSource ), Endpoint( active, activeSource ) );

        DocumentLocation Endpoint( int offset, int? source ) => new( buffer.Side, buffer.Path, string.IsNullOrEmpty( id ) ? null : id, Math.Clamp( offset, 0, textLength ) )
        {
            BlockIndex = index,
            SourceOffset = source
        };
    }
}
