namespace Vipl.BookProof.App;

// TD-83 (#636, audit #527): the one owner of the active document. Only this partial writes State.ActiveSide, State.ActivePath
// and State.ActiveResources; tests/ci/test_active_document.py checks it. Readers ask the workspace and never write it.
public sealed partial class StudioWindow
{
    /// <summary>
    /// Makes a document current after a structural change (a new, split or explicitly opened document) when a rebuild of the
    /// workspace follows: its side, its path and the side's remembered resource change together.
    /// </summary>
    private void SelectDocumentForRebuild( BookSide side, string path )
    {
        State.ActiveSide = side;
        State.ActivePath = path;
        State.ActiveResources[ side ] = path;
    }

    /// <summary>Makes a side current and leaves its document to the rebuild that follows, which reconciles it.</summary>
    private void SelectSideForRebuild( BookSide side ) => State.ActiveSide = side;

    /// <summary>Returns to the Revision at its remembered document, or the first one it still has, as Edit mode opens it.</summary>
    private void ResumeRevisionDocument( Book revision )
    {
        State.ActiveSide = BookSide.Revision;
        State.ActivePath = State.ActiveResources.GetValueOrDefault( BookSide.Revision );
        State.ActivePath = State.ResourceFor( BookSide.Revision, revision );
    }

    /// <summary>
    /// Remembers the document a side shows, as reading or synchronization moves it, and makes it the active path when that
    /// side is active. Returns whether the side is the active one.
    /// </summary>
    private bool RememberSideDocument( BookSide side, string path )
    {
        State.ActiveResources[ side ] = path;
        if ( State.ActiveSide != side )
            return false;

        State.ActivePath = path;
        return true;
    }

    internal void ActivateBookSource( BookSide side, string path )
    {
        var book = Session.BookFor( side );
        if ( book is null )
            return;
        if ( PdfFocused || State.ActiveSide != side )
        {
            CancelSynchronization();
        }

        // The reader takes the pane over from a synchronization that is still moving it.
        if ( Views[ side ].DesignScroll is { } designScroll )
        {
            _syncScroll.Stop( designScroll );
        }

        ClearResourceInspection();
        if ( !WorkspaceState.IsTextResource( book, path ) )
        {
            path = State.ResourceFor( side, book ) ?? book.Documents[ 0 ].Path;
        }

        if ( book.FindDocument( path ) is null )
        {
            State.Scope = BookViewScope.CurrentHtml;
        }

        if ( side == BookSide.Original && State.Mode == WorkMode.Edit )
        {
            SetWorkMode( WorkMode.Compare );
        }

        PdfFocused = false;
        State.ActiveSide = side;
        State.ActivePath = path;
        State.ActiveResources[ side ] = path;
        var view = State.ViewFor( side, path );
        view.Editor = book.FindDocument( path ) is not null ? view.Editor ?? EditorView.Design : EditorView.Code;
        State.Editor = view.Editor.Value;
        UpdateDocumentStatus();
        UpdateEditorContext();
        UpdateStyleInspector();
    }


    /// <summary>Keeps the active side on a loaded book and restores its saved resource and editor.</summary>
    private void ReconcileActiveDocument( Book? before, Book? after )
    {
        var activeBook = Session.BookFor( State.ActiveSide ) ?? after ?? before;
        if ( activeBook == after )
        {
            State.ActiveSide = BookSide.Revision;
        }

        if ( before is not null && activeBook == before )
        {
            State.ActiveSide = BookSide.Original;
        }

        State.ActivePath = activeBook is null ? null : State.ResourceFor( State.ActiveSide, activeBook );
        State.Editor = State.ActivePath is null ? EditorView.Design : State.ViewFor( State.ActiveSide, State.ActivePath ).Editor ?? EditorView.Design;
    }
}
