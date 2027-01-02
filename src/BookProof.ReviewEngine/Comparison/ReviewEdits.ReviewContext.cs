using Vipl.BookProof.Projects.Localization;
using Vipl.BookProof.ReviewEngine.Localization;

namespace Vipl.BookProof.ReviewEngine;

public static partial class ReviewEdits
{
    /// <summary>The books that a decision is about. The change list compares the valid text of the drafts as well (#739), so a decision does too.</summary>
    private sealed record ReviewBooksSnapshot( BookSnapshot Original, BookSnapshot Revision, ImmutableArray<TextResourceEdit> Drafts, CompareOptions Options );

    private sealed record ReviewContext( long Version, BookRevision Original, BookRevision Revision, ReviewBooksSnapshot Inputs )
    {
        internal bool IsCurrent( EditingSession session ) => session.ChangeVersion == Version && session.Project.Options == Inputs.Options &&
            Original.MatchesCurrent( session.Project.Before ) && Revision.MatchesCurrent( session.Project.After );
    }

    private static ReviewContext CaptureReviewContext( EditingSession session, CancellationToken ct )
    {
        var before = session.Project.Before ?? throw new BookOperationRefusedException( ReviewEngineErrors.ReviewNeedsBothBooks );
        var after = session.Project.After ?? throw new BookOperationRefusedException( ProjectsErrors.OpenARevisionFirst );
        var original = BookRevision.Capture( before );
        var revision = BookRevision.Capture( after );
        var inputs = new ReviewBooksSnapshot( BookSnapshot.Capture( before, ct ),
            BookSnapshot.Capture( after, ct ),
            [ .. session.Buffers.Where( buffer => buffer is { Side: BookSide.Revision, Modified: true } ).Select( buffer => new TextResourceEdit( buffer.Path, buffer.ValidPreview ) ) ],
            session.Project.Options );
        return new( session.ChangeVersion, original, revision, inputs );
    }

    private static async Task<Comparison> RestoreReviewComparisonAsync( ReviewBooksSnapshot inputs, CancellationToken ct )
    {
        var before = await inputs.Original.RestoreAsync( ct ).ConfigureAwait( false );
        var after = await inputs.Revision.RestoreAsync( ct ).ConfigureAwait( false );
        after = await after.ApplyTextSourcesAsync( inputs.Drafts, ct ).ConfigureAwait( false );
        return ComparisonEngine.Compare( before, after, inputs.Options, ct );
    }

    private static TextChange RequireReviewTarget( IReadOnlyDictionary<string, TextChange> targets, string fingerprint ) =>
        targets.GetValueOrDefault( fingerprint )
        ?? throw new BookOperationRefusedException( ReviewEngineErrors.ThisChangeIsStaleCompareAgain );
}
