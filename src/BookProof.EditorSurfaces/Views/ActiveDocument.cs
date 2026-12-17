namespace Vipl.BookProof.EditorSurfaces;

/// <summary>Owns the active side, path and remembered resource across editor switches and rebuilds (#636).</summary>
public sealed class ActiveDocument( Func<EditingSession> current )
{
    private WorkspaceState State => current().Workspace;

    /// <summary>
    /// Makes a document current after a structural change (a new, split or explicitly opened document) when a rebuild of the
    /// workspace follows: its side, its path and the side's remembered resource change together.
    /// </summary>
    public void SelectForRebuild( BookSide side, string path )
    {
        State.ActiveSide = side;
        State.ActivePath = path;
        State.ActiveResources[ side ] = path;
    }

    /// <summary>Makes a side current and leaves its document to the rebuild that follows, which reconciles it.</summary>
    public void SelectSideForRebuild( BookSide side ) => State.ActiveSide = side;

    /// <summary>Returns to the Revision at its remembered document, or the first one it still has, as Edit mode opens it.</summary>
    public void ResumeRevision( Book revision )
    {
        State.ActiveSide = BookSide.Revision;
        State.ActivePath = State.ActiveResources.GetValueOrDefault( BookSide.Revision );
        State.ActivePath = State.ResourceFor( BookSide.Revision, revision );
    }

    public void Activate( BookSide side, Book book, string path, Action enterCompare )
    {
        if ( !WorkspaceState.IsTextResource( book, path ) )
        {
            path = State.ResourceFor( side, book ) ?? book.Documents[ 0 ].Path;
        }

        var isDocument = book.FindDocument( path ) is not null;
        if ( !isDocument )
        {
            State.Scope = BookViewScope.CurrentHtml;
        }

        if ( side == BookSide.Original && State.Mode == WorkMode.Edit )
        {
            enterCompare();
        }

        State.PdfFocused = false;
        SelectForRebuild( side, path );
        var view = State.ViewFor( side, path );
        view.Editor = isDocument ? view.Editor ?? EditorView.Design : EditorView.Code;
        State.Editor = view.Editor.Value;
    }

    /// <summary>Keeps the active side on a loaded book and restores its saved resource and editor.</summary>
    public void Reconcile()
    {
        var session = current();
        var before = session.Project.Before;
        var after = session.Project.After;
        var activeBook = session.BookFor( State.ActiveSide ) ?? after ?? before;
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
