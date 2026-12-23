using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App.Workspace;

/// <summary>
/// A document floated into its own window (#579), owned by the workspace. The window shows a view of the document's one draft and
/// history, as the second view of a split does (#583). Its bounds are saved with the workspace and kept within the current monitors'
/// work areas; on single-view platforms the window is an in-app panel. Its caret and its place are those of the pane when it opens and
/// go back to the pane with the document (#623).
/// </summary>
internal sealed class FloatingDocument( Window owner,
    Func<WorkspaceState> state,
    Func<LinkedEditors> linked,
    Func<SourceBuffer, Action<Action>, NativeCodeEditor> createView,
    Action<Control, NativeCodeEditor, SourceBuffer> attachKeys,
    Func<DocumentLocation, Control> header,
    Action redock )
{
    private OpenWindow? _open;

    /// <summary>The window while it is open.</summary>
    internal FloatingToolWindow? Window => _open?.Window;

    /// <summary>The window's view of the draft.</summary>
    internal NativeCodeEditor? View => _open?.View;

    /// <summary>The draft in the window while the reader works there.</summary>
    internal SourceBuffer? EditedDraft => _open is { View.IsKeyboardFocusWithin: true, Buffer: { ReadOnly: false } buffer } ? buffer : null;

    /// <summary>
    /// Whether the document of the pane floats. Its window then opens or comes forward, and it closes once no document of the workspace
    /// floats.
    /// </summary>
    internal bool Shows( SourceBuffer[] buffers )
    {
        var floating = state().FloatingDocument;
        if ( floating is null )
        {
            Close();
        }

        if ( floating is null || state().Mode != WorkMode.Edit || buffers is not [ var buffer ] || floating.Side != buffer.Side || floating.Path != buffer.Path )
            return false;
        Open( buffer, floating );
        // The pane shows no view of the document, so its commands act in the window.
        state().WorkIn( floating.View );
        return true;
    }

    private void Open( SourceBuffer buffer, FloatingDocumentView floating )
    {
        // A project that was opened again has drafts of its own.
        if ( _open is { } open && ReferenceEquals( open.Buffer, buffer ) )
        {
            open.Window.Activate();
            return;
        }

        Close();
        List<Action> release = [];
        var view = createView( buffer, release.Add );
        linked().WorkBeside( buffer, view, floating.View, release.Add );
        FloatingToolWindow window = new( owner, buffer.Path, header( new( buffer.Side, buffer.Path ) ), view );
        window.Place( floating.Bounds );
        attachKeys( window, view, buffer );
        window.Closing += ( _, _ ) =>
        {
            if ( ReferenceEquals( Window, window ) )
            {
                Capture();
            }
        };
        window.Closed += ( _, _ ) =>
        {
            foreach ( var step in release )
            {
                step();
            }

            if ( !ReferenceEquals( Window, window ) )
                return;
            _open = null;
            // Closing the window returns the document to the pane rather than closing it.
            redock();
        };
        _open = new( window, view, buffer );
        window.ShowTool();
        window.Activate();
        window.UpdateLayout();
        linked().RestorePlace( buffer, view, floating.View, DocumentViewport.PlaceIn( floating.View, EditorView.Code ) );
        view.TextArea.Focus();
    }

    internal void Close()
    {
        var window = Window;
        _open = null;
        window?.Close();
    }

    /// <summary>Records where the window stands and what it shows, as the workspace is captured for saving and as the window closes.</summary>
    internal void Capture()
    {
        if ( _open is not { } open || state().FloatingDocument is not { } floating )
            return;
        state().FloatingDocument = floating with
        {
            Bounds = open.Window.CaptureBounds()
        };
        linked().CapturePlace( open.Buffer, open.View, floating.View );
        floating.View.Reading = floating.View.CodeReading;
        floating.View.ActiveSubview = EditorView.Code;
    }

    /// <summary>The window with its view of a draft.</summary>
    private sealed record OpenWindow( FloatingToolWindow Window, NativeCodeEditor View, SourceBuffer Buffer );
}
