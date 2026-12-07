namespace Vipl.BookProof.Core;

public sealed partial class EditingSession
{
    /// <summary>
    /// Replaces the reader's ink as one Undo step against the strokes the caller read, so drawing or erasing a stroke
    /// is undone alone. The book, drafts and selections stay as they are; without a revision there is no history, so
    /// the change is kept without an Undo step.
    /// </summary>
    public void ChangeInk( ImmutableArray<InkStroke> expected, ImmutableArray<InkStroke> updated )
    {
        if ( expected != Workspace.Ink )
        {
            throw new BookOperationRefusedException( ErrorText.InkChanged );
        }

        if ( expected.SequenceEqual( updated ) )
            return;
        if ( Project.After is { } revision )
        {
            _history.Push( CaptureInk( revision, CancellationToken.None ) );
        }

        Workspace.Ink = updated;
        Touch();
    }

    private Snapshot CaptureInk( Book revision, CancellationToken ct ) =>
        Capture( revision, ct ) with
        {
            Ink = Workspace.Ink
        };
}
