namespace Vipl.BookProof.Core;

public sealed partial class EditingSession
{
    private sealed record ReviewBooksSnapshot( BookSnapshot Original, BookSnapshot Revision, CompareOptions Options );

    private sealed record ReviewContext( long Version, BookRevision Original, BookRevision Revision, Snapshot Checkpoint, ReviewBooksSnapshot Inputs )
    {
        internal bool IsCurrent( EditingSession session ) => session.ChangeVersion == Version && session.Project.Options == Inputs.Options &&
            Original.MatchesCurrent( session.Project.Before ) && Revision.MatchesCurrent( session.Project.After );
    }

    private ReviewContext CaptureReviewContext( CancellationToken ct )
    {
        var before = Project.Before ?? throw new BookOperationRefusedException( ErrorText.ReviewNeedsBothBooks );
        var after = Project.After ?? throw new BookOperationRefusedException( ErrorText.OpenARevisionFirst );
        var original = BookRevision.Capture( before );
        var revision = BookRevision.Capture( after );
        var checkpoint = Capture( after, ct );
        var inputs = new ReviewBooksSnapshot( BookSnapshot.Capture( before, ct ), checkpoint.Book, Project.Options );
        return new( ChangeVersion, original, revision, checkpoint, inputs );
    }

    private static async Task<Comparison> RestoreReviewComparisonAsync( ReviewBooksSnapshot inputs, CancellationToken ct )
    {
        var before = await inputs.Original.RestoreAsync( ct ).ConfigureAwait( false );
        var after = await inputs.Revision.RestoreAsync( ct ).ConfigureAwait( false );
        return ComparisonEngine.Compare( before, after, inputs.Options, ct );
    }

    private static TextChange RequireReviewTarget( IReadOnlyDictionary<string, TextChange> targets, string fingerprint ) =>
        targets.GetValueOrDefault( fingerprint )
        ?? throw new BookOperationRefusedException( ErrorText.ThisChangeIsStaleCompareAgain );
}
