using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private FloatingDocument FloatingDocument => field ??= new( this,
        () => State,
        () => Linked,
        SecondCodeView,
        AttachFloatingKeys,
        location => Row( TabActions.RedockHandle( location, () => FloatingDocument.Window, PaneCommands.RedockAsync ),
            IconCommand( DocumentPaneCommands.Redock, DocumentSurfacesText.RedockDocument, "dock" ) ),
        () => Events.Start( PaneCommands.RedockAsync ) );

    /// <summary>The floating document's window while it is open.</summary>
    internal FloatingToolWindow? FloatingDocumentWindow => FloatingDocument.Window;

    /// <summary>The floating window's view of the draft.</summary>
    internal NativeCodeEditor? FloatingDocumentView => FloatingDocument.View;

    /// <summary>
    /// The window of a document takes the keys of the main window (#63). Those for a document act on the one in the window, so it becomes the active one, whose pane shows the note with Redock.
    /// Beside a comparison these commands act in the two panes, and the window leaves the keys alone.
    /// </summary>
    private void AttachFloatingKeys( Control window, NativeCodeEditor view, SourceBuffer buffer )
    {
        AttachWorkspaceKeys( window, null, [ .. InlineFormattingCommands.ToggleIds, DocumentTabCommands.Close ], Enter );
        Shortcuts.AttachSource( view, Enter );
        return;

        bool Enter()
        {
            if ( State is not { Mode: WorkMode.Edit, FloatingDocument: { } floating } )
                return false;
            if ( !ReferenceEquals( ActiveBuffer, buffer ) )
            {
                ActivateBookSource( buffer.Side, buffer.Path );
                Events.Start( RefreshAfterStructureChangeAsync );
            }

            State.WorkIn( floating.View );
            return true;
        }
    }

    /// <summary>
    /// The document pane's content: a note with Redock while its document is in its own window, otherwise the document's views, which
    /// are built only then so the floating document has no view in the pane.
    /// </summary>
    private Control WithFloatingDocument( SourceBuffer[] buffers, Func<Control> views ) => FloatingDocument.Shows( buffers )
        ? DocumentPanes.Placeholder( UiText.Format( DocumentSurfacesText.DocumentShownInItsOwnWindow, Path.GetFileName( buffers[ 0 ].Path ) ),
            Cmd( DocumentPaneCommands.Redock, DocumentSurfacesText.RedockDocument, "document" ) )
        : SplitPresenter.Compose( views(), buffers );
}
