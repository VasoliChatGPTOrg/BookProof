using Xunit;

namespace Vipl.BookProof.Tests;

public sealed partial class CoreSuite
{
    [ Fact( DisplayName = "A correction invalidates only its content identity and retains repeated unchanged hunks across shifted Revision offsets" ) ]
    public async Task CorrectionInvalidation()
    {
        var ( session, comparison ) = await BatchFixture();
        foreach ( var change in comparison.Changes )
        {
            session.MarkReviewed( change, true );
        }

        var original = session.Project.Before!;
        var originalBytes = original.OriginalContent;
        var selected = comparison.Changes.First();
        var expected = comparison.Changes.Skip( 1 ).Select( change => change.Fingerprint ).ToArray();
        await session.ReviewChangeAsync( comparison, selected, ChangeReviewAction.ApplyCorrection, "substantially revised", ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.Reviewed.SetEquals( expected ), "Correction lost unchanged decisions or kept the changed occurrence" );
        var fresh = ComparisonEngine.Compare( session.Project.Before!, session.Project.After!, session.Project.Options, ct: TestContext.Current.CancellationToken );
        Assert.True( fresh.Changes.Last().AfterStart != comparison.Changes.Last().AfterStart, "The test did not shift later Revision offsets" );
        Assert.True( fresh.Changes.Count( change => expected.Contains( change.Fingerprint ) ) == expected.Length, "An unchanged occurrence lost its stable fingerprint" );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.Reviewed.SetEquals( comparison.Changes.Select( change => change.Fingerprint ) ), "Undo did not restore decisions for the restored text" );
        await session.RedoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.Reviewed.SetEquals( expected ), "Redo restored a decision for superseded content" );
        Assert.True( original.OriginalContent.SequenceEqual( originalBytes ), "Decision retention changed Original bytes" );
    }

    [ Fact( DisplayName = "Applying drafts invalidates changed hunks while retaining decisions in an untouched file" ) ]
    public async Task AppliedDraftDecisions()
    {
        var ( session, comparison ) = await BatchFixture();
        foreach ( var change in comparison.Changes )
        {
            session.MarkReviewed( change, true );
        }

        var retained = comparison.Changes.Where( change => comparison.FileOf( change )?.Path == "b.xhtml" ).Select( change => change.Fingerprint ).ToArray();
        var buffer = session.Open( BookSide.Revision, "a.xhtml" );
        session.UpdateDraft( buffer, buffer.Draft.Replace( "new", "corrected", StringComparison.Ordinal ) );
        await session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( !buffer.Modified && session.Project.Reviewed.SetEquals( retained ), "Apply cleared an unrelated file or retained obsolete decisions" );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        // afe3b707. Undo must restore the original identities, including decisions invalidated by Apply.
        Assert.True( session.Project.Reviewed.SetEquals( comparison.Changes.Select( change => change.Fingerprint ) ) );
        Assert.True( session.Project.Reviewed.Count == comparison.Changes.Count, "Undo of Apply lost the preceding review state" );
    }

    [ Fact( DisplayName = "Decision-only Redo validates old flags against the current baseline without replacing either live book" ) ]
    public async Task DecisionOnlyReview()
    {
        var ( session, comparison ) = await BatchFixture();
        await session.AcceptBatchAsync( session.PreviewAcceptBatch( comparison, comparison.Changes, ReviewBatchScope.VisibleQueue ), ct: TestContext.Current.CancellationToken );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        var original = await ChapterBook( ( "different.xhtml", "<p>Another baseline</p>" ) );
        session.SetBook( BookSide.Original, original );
        var revision = session.Project.After;
        await session.RedoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.Reviewed.Count == 0, "Decision-only Redo accepted obsolete identities" );
        Assert.True( ReferenceEquals( original, session.Project.Before )
            && ReferenceEquals( revision, session.Project.After ), "Decision-only Redo replaced a live book" );
    }
}
