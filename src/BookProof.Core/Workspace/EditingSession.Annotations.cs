namespace Vipl.BookProof.Core;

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
            throw new BookOperationRefusedException( ErrorText.AnnotationsChanged );
        }

        if ( expected.SequenceEqual( updated ) )
            return;
        if ( Project.After is { } revision )
        {
            _history.Push( CaptureAnnotations( revision, CancellationToken.None ) );
        }

        Workspace.Annotations = updated;
        Touch();
    }

    private Snapshot CaptureAnnotations( Book revision, CancellationToken ct ) =>
        Capture( revision, ct ) with
        {
            Annotations = Workspace.Annotations
        };
}
