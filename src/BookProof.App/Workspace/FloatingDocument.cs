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
    Func<DocumentLocation, Control> header,
    Action redock )
{
    /// <summary>The window while it is open, tagged with the document it shows.</summary>
    internal FloatingToolWindow? Window { get; private set; }

    /// <summary>The window's view of the draft.</summary>
    internal NativeCodeEditor? View { get; private set; }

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
        return true;
    }

    private void Open( SourceBuffer buffer, FloatingDocumentView floating )
    {
        if ( Window is { Tag: DocumentLocation shown } open && shown.Side == buffer.Side && shown.Path == buffer.Path )
        {
            open.Activate();
            return;
        }

        Close();
        List<Action> release = [];
        var view = createView( buffer, release.Add );
        DocumentLocation location = new( buffer.Side, buffer.Path );
        FloatingToolWindow window = new( owner, buffer.Path, header( location ), view )
        {
            Tag = location
        };
        window.Place( floating.Bounds );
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
            Window = null;
            View = null;
            // Closing the window returns the document to the pane rather than closing it.
            redock();
        };
        Window = window;
        View = view;
        window.ShowTool();
        window.UpdateLayout();
        linked().RestorePlace( buffer, view, floating.View, DocumentViewport.PlaceIn( floating.View, EditorView.Code ) );
        view.TextArea.Focus();
    }

    internal void Close()
    {
        var window = Window;
        Window = null;
        View = null;
        window?.Close();
    }

    /// <summary>Records where the window stands and what it shows, as the workspace is captured for saving and as the window closes.</summary>
    internal void Capture()
    {
        if ( Window is not { Tag: DocumentLocation shown } window || View is not { } view || state().FloatingDocument is not { } floating )
            return;
        state().FloatingDocument = floating with
        {
            Bounds = window.CaptureBounds()
        };
        if ( linked().Session.FindBuffer( shown.Side, shown.Path ) is not { } buffer )
            return;
        linked().CapturePlace( buffer, view, floating.View );
        floating.View.Reading = floating.View.CodeReading;
        floating.View.ActiveSubview = EditorView.Code;
    }
}
