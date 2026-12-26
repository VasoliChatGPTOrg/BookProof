using Vipl.BookProof.Projects.Localization;

namespace Vipl.BookProof.Projects;

public sealed partial class EditingSession
{
    /// <summary>
    /// Replaces the reader's annotations as one Undo step against the list the caller read. The book, drafts and selections stay as
    /// they are; without a revision there is no history, so the change is kept without an Undo step.
    /// </summary>
    public void ChangeAnnotations( ImmutableArray<ReadingAnnotation> expected, ImmutableArray<ReadingAnnotation> updated )
    {
        if ( expected != Workspace.Annotations )
        {
            throw new BookOperationRefusedException( ProjectsErrors.AnnotationsChanged );
        }

        ChangeReadingMarks( expected, updated, CaptureAnnotations, static ( workspace, marks ) => workspace.Annotations = marks );
    }

    /// <summary>
    /// Replaces the reader's ink as one Undo step against the strokes the caller read, so drawing or erasing a stroke
    /// is undone alone. The book, drafts and selections stay as they are; without a revision there is no history, so
    /// the change is kept without an Undo step.
    /// </summary>
    public void ChangeInk( ImmutableArray<InkStroke> expected, ImmutableArray<InkStroke> updated )
    {
        if ( expected != Workspace.Ink )
        {
            throw new BookOperationRefusedException( ProjectsErrors.InkChanged );
        }

        ChangeReadingMarks( expected, updated, CaptureInk, static ( workspace, marks ) => workspace.Ink = marks );
    }

    private void ChangeReadingMarks<T>( ImmutableArray<T> expected, ImmutableArray<T> updated, Func<Book, CancellationToken, Snapshot> capture,
        Action<WorkspaceState, ImmutableArray<T>> store )
    {
        if ( expected.SequenceEqual( updated ) )
            return;
        if ( Project.After is { } revision )
        {
            _history.Push( capture( revision, CancellationToken.None ) with
            {
                Order = _clock.Next()
            } );
        }

        store( Workspace, updated );
        Touch();
    }

    /// <summary>The marked texts of the revision that no buffer holds; a buffer follows its own edits.</summary>
    private ( string Path, string Source )[] MarkedClosedText() => Project.After is { } book
        ?
        [
            .. Workspace.MarkedText( BookSide.Revision )
                .Where( path => FindBuffer( BookSide.Revision, path ) is null && book.FindResource( path ) is { IsText: true } )
                .Select( path => ( path, book.GetResourceSource( path ) ) )
        ]
        : [];

    /// <summary>Keeps the marks on their words after a command, Undo or Redo changed resources that are not open.</summary>
    private void FollowClosedText( IEnumerable<( string Path, string Source )> marked )
    {
        foreach ( var ( path, source ) in marked )
        {
            if ( Project.After?.FindResource( path ) is { IsText: true } )
            {
                Workspace.FollowEdit( BookSide.Revision, path, source, Project.After.GetResourceSource( path ) );
            }
        }
    }

    private Snapshot CaptureAnnotations( Book revision, CancellationToken ct ) =>
        Capture( revision, ct ) with
        {
            Annotations = Workspace.Annotations
        };

    private Snapshot CaptureInk( Book revision, CancellationToken ct ) =>
        Capture( revision, ct ) with
        {
            Ink = Workspace.Ink
        };
}
