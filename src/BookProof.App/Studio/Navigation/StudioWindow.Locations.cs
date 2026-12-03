using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private DocumentLocation SourceLocation( SourceBuffer buffer, int offset )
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

    private DesignDocument SourceLocationModel( SourceBuffer buffer ) => Views[ buffer.Side ].SourceModel( buffer, Session.BookFor( buffer.Side ) );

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
            SuppressCaretViewportReads( buffer.Side );
            NavigationChanged( buffer.Side, false );
        }
    }

    private int ResolveSourceOffset( SourceBuffer buffer, DocumentLocation? location, int fallback )
    {
        if ( location is null )
            return Math.Clamp( fallback, 0, buffer.Draft.Length );
        if ( buffer.Error is not null || Session.BookFor( buffer.Side )?.FindDocument( buffer.Path ) is null )
            return Math.Clamp( location.SourceOffset ?? fallback, 0, buffer.Draft.Length );
        return SourceLocationModel( buffer ).SourceOffsetAtLocation( location ) ?? Math.Clamp( location.SourceOffset ?? fallback, 0, buffer.Draft.Length );
    }

    private void RestoreCodeSelection( SourceBuffer buffer, NativeCodeEditor editor, DocumentViewState state )
    {
        var anchor = ResolveSourceOffset( buffer, state.Selection?.Anchor, state.SelectionStart );
        var active = ResolveSourceOffset( buffer, state.Selection?.Active, state.SelectionEnd );
        new SourceSelection( anchor, active ).Restore( editor );
    }

    private void CaptureDesignSelection( SourceBuffer buffer, int index, string? id, int anchor, int active, int textLength, int? anchorSource = null, int? activeSource = null )
    {
        var state = State.ViewFor( buffer.Side, buffer.Path );
        state.ActiveSubview = EditorView.Design;
        state.Selection = new( new( buffer.Side, buffer.Path, string.IsNullOrEmpty( id ) ? null : id, Math.Clamp( anchor, 0, textLength ) )
        {
            BlockIndex = index,
            SourceOffset = anchorSource
        },
            new( buffer.Side, buffer.Path, string.IsNullOrEmpty( id ) ? null : id, Math.Clamp( active, 0, textLength ) )
            {
                BlockIndex = index,
                SourceOffset = activeSource
            } );
        state.Position = state.Selection.Active;
        LinkDesignSelection( buffer );
        if ( State.ActiveSide == buffer.Side && State.ActivePath == buffer.Path )
        {
            UpdateStyleInspector();
            UpdateDocumentStatus();
        }
        NavigationChanged( buffer.Side, false );
    }
}
