using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App.Workspace;

/// <summary>
/// A document floated into its own window (#579), owned by the workspace. The window shows a view of the document's one draft and
/// history, as the second view of a split does (#583). Its bounds are saved with the workspace and kept within the current monitors'
/// work areas; on single-view platforms the window is an in-app panel.
/// </summary>
internal sealed class FloatingDocument( Window owner,
    Func<WorkspaceState> state,
    Func<SourceBuffer, Action<Action>, NativeCodeEditor> createView,
    Func<string, Control> header,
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
        Open( buffer, floating.Bounds );
        return true;
    }

    private void Open( SourceBuffer buffer, FloatingToolBounds? bounds )
    {
        if ( Window is { Tag: DocumentLocation shown } open && shown.Side == buffer.Side && shown.Path == buffer.Path )
        {
            open.Activate();
            return;
        }

        Close();
        List<Action> release = [];
        var view = createView( buffer, release.Add );
        FloatingToolWindow window = new( owner, buffer.Path, header( buffer.Path ), view )
        {
            Tag = new DocumentLocation( buffer.Side, buffer.Path )
        };
        window.Place( bounds );
        window.Closing += ( _, _ ) =>
        {
            if ( ReferenceEquals( Window, window ) )
            {
                CaptureBounds();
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
    }

    internal void Close()
    {
        var window = Window;
        Window = null;
        View = null;
        window?.Close();
    }

    /// <summary>Records where the window stands, as the workspace is captured for saving and as the window closes.</summary>
    internal void CaptureBounds()
    {
        if ( Window is { } window && state().FloatingDocument is { } floating )
        {
            state().FloatingDocument = floating with
            {
                Bounds = window.CaptureBounds()
            };
        }
    }
}
