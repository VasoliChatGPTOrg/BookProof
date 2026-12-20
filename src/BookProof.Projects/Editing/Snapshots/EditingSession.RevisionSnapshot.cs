using Vipl.BookProof.Projects.Localization;

namespace Vipl.BookProof.Projects;

public sealed partial class EditingSession
{
    /// <summary>
    /// The Revision as it reads with its valid drafts, as an immutable snapshot for work that only produces output, such
    /// as printing (#446). Nothing is written: the Revision, its drafts and the history stay as they are. The drafts are
    /// staged over a copy without the edit-conformance policy, which governs what may be saved, not what may be shown.
    /// </summary>
    /// <exception cref="BookOperationRefusedException">No Revision is open, or a draft is invalid or conflicts with its source.</exception>
    public async Task<BookSnapshot> CaptureRevisionWithDraftsAsync( CancellationToken ct = default )
    {
        var book = Project.After ?? throw new BookOperationRefusedException( ProjectsErrors.OpenARevisionEPUBFirst );
        var drafts = CaptureRevisionDrafts( book );
        var snapshot = BookSnapshot.Capture( book, ct );
        if ( drafts.IsEmpty )
            return snapshot;

        return await Task.Run( async () =>
            {
                var staged = await snapshot.RestoreAsync( ct ).ConfigureAwait( false );
                staged = await staged.ApplyTextSourcesAsync( drafts, ct ).ConfigureAwait( false );
                return BookSnapshot.Capture( staged, ct );
            },
            ct );
    }

    /// <summary>
    /// The Original as an immutable snapshot for work that only produces output, such as the before print of a print
    /// comparison (#591); null where the project has no Original. The Original is only read.
    /// </summary>
    public BookSnapshot? CaptureOriginal( CancellationToken ct = default ) => Project.Before is { } before ? BookSnapshot.Capture( before, ct ) : null;
}
